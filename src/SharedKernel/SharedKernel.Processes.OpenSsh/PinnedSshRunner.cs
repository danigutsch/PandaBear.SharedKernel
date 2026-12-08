using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Processes.OpenSsh;

/// <summary>Runs a Linux process through OpenSSH with a dedicated identity and an immutable host pin.</summary>
public sealed class PinnedSshRunner : IProcessRunner, IDisposable
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly SshTarget target;
    private readonly IExecutableResolver executables;
    private readonly IProcessRunner controller;
    private readonly bool useSudo;
    private readonly DirectoryInfo scope;
    private bool disposed;

    private PinnedSshRunner(SshTarget target, IExecutableResolver executables, IProcessRunner controller, bool useSudo, DirectoryInfo scope)
    {
        this.target = target;
        this.executables = executables;
        this.controller = controller;
        this.useSudo = useSudo;
        this.scope = scope;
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
        SshTarget target, IExecutableResolver executables, IProcessRunner controller, bool useSudo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(executables);
        ArgumentNullException.ThrowIfNull(controller);
        cancellationToken.ThrowIfCancellationRequested();
        if (target.Address is null || target.Port is < 1 or > 65535
            || (target.Address.AddressFamily == AddressFamily.InterNetworkV6 && target.Address.ScopeId != 0)
            || string.IsNullOrEmpty(target.User) || target.User[0] == '-'
            || !target.User.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
        {
            return Invalid("The SSH endpoint or login account is invalid.");
        }

        if (string.IsNullOrWhiteSpace(target.KnownHostsFile) || string.IsNullOrWhiteSpace(target.IdentityFile)
            || !Path.IsPathFullyQualified(target.KnownHostsFile) || !Path.IsPathFullyQualified(target.IdentityFile)
            || !File.Exists(target.IdentityFile) || target.IdentityFile.Any(char.IsControl)
            || target.IdentityFile.Contains("${", StringComparison.Ordinal))
        {
            return Invalid("Supply an absolute host pin path and an existing absolute login identity path.");
        }

        DirectoryInfo? temporary = null;
        try
        {
            const int limit = 16 * 1024;
            if (new FileInfo(target.KnownHostsFile).Length is <= 0 or > limit)
            {
                return Invalid("The dedicated SSH host pin file must be nonempty and at most 16 KiB.");
            }

            var bytes = await BoundedReader.ReadFile(target.KnownHostsFile, limit, cancellationToken).ConfigureAwait(false);
            var entry = bytes is null ? null : HostEntry(target, StrictUtf8.GetString(bytes));
            if (entry is null)
            {
                return Invalid("The trust file must pin exactly one Ed25519 host key for the requested endpoint.");
            }

            temporary = Directory.CreateTempSubdirectory("inventory-ssh-");
            await File.WriteAllTextAsync(Path.Combine(temporary.FullName, "known_hosts"), entry + "\n", StrictUtf8, cancellationToken).ConfigureAwait(false);
            var runner = new PinnedSshRunner(target, executables, controller, useSudo, temporary);
            temporary = null;
            return Result.Ok(runner);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return Invalid("The SSH host pin could not be read or staged.");
        }
        finally
        {
            temporary?.Delete(true);
        }
    }

    /// <inheritdoc />
    /// <remarks>Guest paths use POSIX syntax. Arguments come from ArgumentList. The guest uses the invariant locale and does not inherit the controller environment.</remarks>
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken) =>
        controller.Run(CreateCommand(startInfo), forward, cancellationToken);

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
    public Task<ProcessOutput> Upload(string localFile, string guestFile, CancellationToken cancellationToken)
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
        return controller.Run(client, null, cancellationToken);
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
        // A missing -i file is discarded by OpenSSH, which would then try its default identities.
        var identity = target.IdentityFile.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal).Replace("%", "%%", StringComparison.Ordinal);
        info.ArgumentList.Add("-o");
        info.ArgumentList.Add("IdentityFile=\"" + identity + "\"");
        foreach (var option in new[]
        {
            "BatchMode=yes", "PreferredAuthentications=publickey", "IdentitiesOnly=yes", "IdentityAgent=none",
            "StrictHostKeyChecking=yes", "UpdateHostKeys=no", "VerifyHostKeyDNS=no", "HostKeyAlgorithms=ssh-ed25519",
            "GlobalKnownHostsFile=none", "UserKnownHostsFile=known_hosts", "ClearAllForwardings=yes",
            "ConnectTimeout=15", "User=" + target.User, "Port=" + target.Port.ToString(CultureInfo.InvariantCulture),
        })
        {
            info.ArgumentList.Add("-o");
            info.ArgumentList.Add(option);
        }

        return info;
    }

    private string Resolve(string executable) => executables.Find(executable) is { } path && Path.IsPathFullyQualified(path)
        ? path : throw new InvalidOperationException("The controller requires an installed OpenSSH client.");

    private static string? HostEntry(SshTarget target, string text)
    {
        var line = text.TrimEnd('\r', '\n');
        var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var host = target.Port == 22 ? target.Address.ToString() : string.Create(CultureInfo.InvariantCulture, $"[{target.Address}]:{target.Port}");
        if (line.AsSpan().ContainsAny('\r', '\n') || fields.Length < 3 || fields[0] != host || fields[1] != "ssh-ed25519")
        {
            return null;
        }

        var key = AgeRecipient.Create(fields[1] + " " + fields[2]);
        return key.IsSuccess ? host + " " + key.Value.Value : null;
    }

    private static Result<PinnedSshRunner> Invalid(string message) => Result.Invalid<PinnedSshRunner>(message, "ssh", message);
}
