using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using SharedKernel.Results;

namespace SharedKernel.Processes.OpenSsh;

/// <summary>Runs a Linux process through OpenSSH with a dedicated identity and an immutable host pin.</summary>
public sealed class PinnedSshRunner : IProcessRunner, IDisposable
{
    private readonly SshTarget target;
    private readonly IExecutableResolver executables;
    private readonly IProcessRunner controller;
    private readonly bool useSudo;
    private readonly DirectoryInfo scope;
    private readonly string? proxyCommand;
    private bool disposed;

    private PinnedSshRunner(SshTarget target, IExecutableResolver executables, IProcessRunner controller, bool useSudo, DirectoryInfo scope, string? proxyCommand)
    {
        this.target = target;
        this.executables = executables;
        this.controller = controller;
        this.useSudo = useSudo;
        this.scope = scope;
        this.proxyCommand = proxyCommand;
    }

    /// <summary>Snapshots one independently recorded Ed25519 host entry before starting an SSH process.</summary>
    /// <param name="target">The target, its operator-supplied public host key entry and its login identity reference.</param>
    /// <param name="executables">Resolves controller-side OpenSSH tools.</param>
    /// <param name="controller">Runs controller-side OpenSSH processes.</param>
    /// <param name="useSudo">Whether to execute guest commands through noninteractive sudo.</param>
    /// <param name="cancellationToken">Cancels creating the session.</param>
    /// <returns>The transport, or a diagnostic that omits paths, addresses and keys.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="OperationCanceledException">Creating the transport was canceled.</exception>
    public static async Task<Result<PinnedSshRunner>> Open(
        SshTarget target, IExecutableResolver executables, IProcessRunner controller, bool useSudo, CancellationToken cancellationToken) =>
        await Open(target, executables, controller, useSudo, [], cancellationToken).ConfigureAwait(false);

    /// <summary>Opens the transport like the other overload, over the standard input and output of a program instead of a direct connection.</summary>
    /// <param name="target">The target, its operator-supplied public host key entry and its login identity reference.</param>
    /// <param name="executables">Resolves controller-side OpenSSH tools.</param>
    /// <param name="controller">Runs controller-side OpenSSH processes.</param>
    /// <param name="useSudo">Whether to execute guest commands through noninteractive sudo.</param>
    /// <param name="proxyCommand">
    /// The absolute path of the program and its first arguments. The address and the port of the target follow them. Each word reaches the program
    /// as it is: OpenSSH hands the command to <c>/bin/sh</c>, so every word is quoted, and its percent signs are escaped. Empty for a direct connection.
    /// </param>
    /// <param name="cancellationToken">Cancels creating the session.</param>
    /// <returns>The transport, or a diagnostic that omits paths, addresses and keys.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The program has no absolute path, or a word is null or has a control character or a backslash, which shells quote differently.</exception>
    /// <exception cref="OperationCanceledException">Creating the transport was canceled.</exception>
    public static async Task<Result<PinnedSshRunner>> Open(
        SshTarget target,
        IExecutableResolver executables,
        IProcessRunner controller,
        bool useSudo,
        IReadOnlyList<string> proxyCommand,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(executables);
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(proxyCommand);
        var proxy = ProxyCommand(proxyCommand);
        cancellationToken.ThrowIfCancellationRequested();
        var staged = await SshHostPin.Stage(target, cancellationToken).ConfigureAwait(false);
        return staged.TryGetError(out var error) ? Result<PinnedSshRunner>.FromError(error)
            : Result.Ok(new PinnedSshRunner(target, executables, controller, useSudo, staged.Value, proxy));
    }

    /// <inheritdoc />
    /// <remarks>Guest paths use POSIX syntax. Arguments come from ArgumentList. The guest uses the invariant locale and does not inherit the controller environment.</remarks>
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken) =>
        await controller.Run(CreateCommand(startInfo), forward, cancellationToken).ConfigureAwait(false);

    /// <summary>Builds a pinned client invocation for a caller that needs bounded binary input or output.</summary>
    /// <remarks>Keep this transport open until the client exits. Pass sensitive input through the redirected standard input.</remarks>
    /// <param name="startInfo">The guest executable, individual arguments and optional POSIX working directory.</param>
    /// <returns>The controller command with the same trust options as <see cref="Run"/>.</returns>
    /// <exception cref="ArgumentNullException">The guest command is null.</exception>
    public ProcessStartInfo CreateCommand(ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        var local = CreateClient("ssh");
        local.ArgumentList.Add("-T");
        local.ArgumentList.Add("--");
        local.ArgumentList.Add(target.Address.ToString());
        local.ArgumentList.Add(GuestCommand.Format(startInfo, useSudo));
        return local;
    }

    /// <summary>Transfers a local artifact using the SFTP subsystem to an absolute, operator-selected staging path. Runs as the login account.</summary>
    /// <param name="localFile">Absolute path of the controller file.</param>
    /// <param name="guestFile">Absolute POSIX staging filename.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>The client exit code and its captured diagnostics.</returns>
    /// <exception cref="ArgumentException">A path is not a suitable absolute file path.</exception>
    public async Task<ProcessOutput> Upload(string localFile, string guestFile, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(guestFile);
        if (!Path.IsPathFullyQualified(localFile) || guestFile[0] != '/' || guestFile.Split('/').Skip(1).Any(static segment => segment is "" or "." or "..")
            || guestFile.Any(char.IsControl))
        {
            throw new ArgumentException("Supply an absolute local filename and an absolute guest filename without traversal.");
        }

        var client = CreateClient("scp");
        client.ArgumentList.Add("-s");
        client.ArgumentList.Add("-S");
        client.ArgumentList.Add(Resolve("ssh"));
        client.ArgumentList.Add("--");
        client.ArgumentList.Add(localFile);
        var address = target.Address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{target.Address}]" : target.Address.ToString();
        client.ArgumentList.Add(address + ":" + guestFile);
        return await controller.Run(client, null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!disposed)
        {
            scope.Delete(true);
            disposed = true;
        }
    }

    private ProcessStartInfo CreateClient(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var info = new ProcessStartInfo(Resolve(name))
        {
            WorkingDirectory = scope.FullName,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        ProcessEnvironment.RemoveForgeTokens(info);
        ProcessEnvironment.Remove(info, ["SSH_AUTH_SOCK", "SSH_ASKPASS", "SSH_ASKPASS_REQUIRE"]);
        info.ArgumentList.Add("-F");
        info.ArgumentList.Add("none");
        // WHY: A missing -i file is discarded by OpenSSH, which would then try its default identities.
        var identity = target.IdentityFile.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal).Replace("%", "%%", StringComparison.Ordinal);
        info.ArgumentList.Add("-o");
        info.ArgumentList.Add("IdentityFile=\"" + identity + "\"");
        foreach (var option in new[]
        {
            "BatchMode=yes", "PreferredAuthentications=publickey", "IdentitiesOnly=yes", "IdentityAgent=none",
            "StrictHostKeyChecking=yes", "UpdateHostKeys=no", "VerifyHostKeyDNS=no", "HostKeyAlgorithms=ssh-ed25519",
            "GlobalKnownHostsFile=none", "UserKnownHostsFile=known_hosts", "KnownHostsCommand=none",
            "ControlMaster=no", "ControlPath=none", "ClearAllForwardings=yes", "ForwardAgent=no", "ForwardX11=no",
            "ConnectTimeout=15", "User=" + target.User, "Port=" + target.Port.ToString(CultureInfo.InvariantCulture),
        })
        {
            info.ArgumentList.Add("-o");
            info.ArgumentList.Add(option);
        }

        if (proxyCommand is not null)
        {
            info.ArgumentList.Add("-o");
            info.ArgumentList.Add("ProxyCommand=" + proxyCommand);

            // WHY: OpenSSH starts the proxy with the shell that this names, and the shell of the account can read start files or quote differently.
            info.Environment["SHELL"] = "/bin/sh";
        }

        return info;
    }

    private static string? ProxyCommand(IReadOnlyList<string> words)
    {
        if (words.Count == 0)
        {
            return null;
        }

        if (words.Any(static word => word is null || word.Contains('\\', StringComparison.Ordinal) || word.Any(char.IsControl)) || words[0] is not ['/', ..])
        {
            throw new ArgumentException("Supply the absolute path of the proxy program and arguments without control characters and backslashes.", nameof(words));
        }

        var quoted = words.Select(static word =>
            $"'{word.Replace("'", "'\\''", StringComparison.Ordinal).Replace("%", "%%", StringComparison.Ordinal)}'");
        return string.Join(' ', quoted) + " %h %p";
    }

    private string Resolve(string executable) => executables.Find(executable) is { } path && Path.IsPathFullyQualified(path)
        ? path : throw new InvalidOperationException("The controller requires an installed OpenSSH client.");
}
