using System.Globalization;
using System.Text;
using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Makes the OpenSSH server of Debian or Ubuntu listen through a systemd socket on a declared port, with the settings of the repository, and
/// only while the account has an authorized key. It checks the settings before it starts the socket, and turns the server off when
/// no key is left. It does not install the server.
/// </summary>
public sealed class SshListenerStep : IConvergenceStep
{
    private const string Systemctl = "/usr/bin/systemctl";
    private const string Install = "/usr/bin/install";
    private const string Server = "/usr/sbin/sshd";
    private const string Socket = "ssh.socket";
    private const string Service = "ssh.service";

    private readonly SshListenerDeclaration _declaration;
    private readonly string _root;
    private readonly string _home;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The listener.</param>
    /// <param name="root">The absolute repository root that the hardening file is below.</param>
    /// <param name="home">The absolute home directory of the declared account, which runs the step.</param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs the programs that change the host with administrator rights: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid, or a directory is not absolute.</exception>
    public SshListenerStep(SshListenerDeclaration declaration, string root, string home, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(Path.IsPathFullyQualified(root) ? null : "The repository root must be an absolute path.", nameof(root));
        _declaration = declaration;
        _root = root;
        _home = HomeDescent.Normalize(home);
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "ssh-listener";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        if (!Directory.Exists(Path.Join(SystemRoot, "run/systemd/system")))
        {
            return StepObservation.Blocked("systemd does not run on this host, and the SSH listener is a systemd socket.");
        }

        var changes = await PlanFiles(cancellationToken).ConfigureAwait(false);

        // WHY: The files come first, so a server that is installed later never runs without them.
        if (File.Exists(Path.Join(SystemRoot, Server)))
        {
            await PlanUnits(changes, cancellationToken).ConfigureAwait(false);
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    private async Task<List<PlannedChange>> PlanFiles(CancellationToken cancellationToken)
    {
        var source = RepositoryPath.Parse(_declaration.Hardening).ResolveUnder(_root);
        var settings = await InstalledFile.ReadContent(source, cancellationToken).ConfigureAwait(false);
        var hardening = TemplateText.Decode(settings.Span);
        List<PlannedChange> changes = [];
        foreach (var (path, text) in SshListenerFiles.Render(_declaration, hardening, _home))
        {
            var content = Encoding.UTF8.GetBytes(text);
            if (!await IsInstalled(path, content, cancellationToken).ConfigureAwait(false))
            {
                changes.Add(Change($"install {path}", async token => await InstallFile(path, content, token).ConfigureAwait(false)));
            }
        }

        return changes;
    }

    private async Task PlanUnits(List<PlannedChange> changes, CancellationToken cancellationToken)
    {
        var socket = await State(Socket, cancellationToken).ConfigureAwait(false);
        var service = await State(Service, cancellationToken).ConfigureAwait(false);
        if (!socket.IsLoaded)
        {
            throw new InvalidOperationException($"systemd has no unit {Socket}. The step needs the OpenSSH server of Debian or Ubuntu.");
        }

        var needsReload = changes.Count > 0 || socket.NeedsReload || service.NeedsReload;
        if (needsReload)
        {
            changes.Add(Change("reload systemd", async token => await Elevated([Systemctl, "daemon-reload"], token).ConfigureAwait(false)));
        }

        if (!await HasKey(cancellationToken).ConfigureAwait(false))
        {
            if (socket.IsOn || service.IsOn)
            {
                changes.Add(Change(
                    $"turn the SSH listener off, because {_declaration.Account} has no authorized key",
                    async token => await Elevated([Systemctl, "disable", "--now", Service, Socket], token).ConfigureAwait(false)));
            }
        }
        else if (needsReload || !socket.IsActive || !socket.IsEnabled)
        {
            changes.Add(Change(
                string.Create(CultureInfo.InvariantCulture, $"check the settings of the SSH server and listen on port {_declaration.Port} for {_declaration.Account}"),
                Start));
        }
    }

    /// <summary>Starts the socket with its current files. An open session goes on, because only the listening units stop.</summary>
    private async Task Start(CancellationToken cancellationToken)
    {
        // WHY: sshd refuses to check its settings without the directory that its unit otherwise creates.
        await Elevated([Install, "-d", "-m", "0755", "--", "/run/sshd"], cancellationToken).ConfigureAwait(false);
        await Elevated([Server, "-t"], cancellationToken).ConfigureAwait(false);
        await Elevated([Systemctl, "stop", Service, Socket], cancellationToken).ConfigureAwait(false);
        await Elevated([Systemctl, "enable", "--now", Socket], cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> IsInstalled(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var actual = Path.Join(SystemRoot, path);
        if (!File.Exists(actual))
        {
            return false;
        }

        var installed = await InstalledFile.ReadContent(actual, cancellationToken).ConfigureAwait(false);
        return installed.Span.SequenceEqual(content.Span)
            && (OperatingSystem.IsWindows() || (File.GetUnixFileMode(actual) & HomeFileModes.WritableByOthers) == 0);
    }

    private async Task InstallFile(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        // WHY: Such a directory is for its owner only, so no other account can exchange the file before root copies it.
        var staging = Directory.CreateTempSubdirectory("workstation-");
        try
        {
            var staged = Path.Join(staging.FullName, "file");
            await File.WriteAllBytesAsync(staged, content, cancellationToken).ConfigureAwait(false);
            await Elevated([Install, "-D", "-m", "0644", "--", staged, path], cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    private async Task<bool> HasKey(CancellationToken cancellationToken)
    {
        HomeDescent descent = new(_home, RepositoryPath.Parse($".ssh/{AuthorizedKeysText.FileName}"), AllowsGroupWrite: false);
        var file = await HomeWrite.Observe(descent, cancellationToken).ConfigureAwait(false);
        return file is not null && AuthorizedKeysText.HasEntry(file.Content.Span);
    }

    private async Task<SshUnitState> State(string unit, CancellationToken cancellationToken)
    {
        var output = await _observer.Run(HostProgram.StartInfo(Systemctl, "show", SshUnitState.Properties, unit), null, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0 || output.StandardOutput.Contains("LoadState=not-found", StringComparison.Ordinal)
            ? SshUnitState.Parse(unit, output.StandardOutput)
            : throw HostProgram.Failed($"systemctl show {unit}", output);
    }

    private async Task Elevated(string[] command, CancellationToken cancellationToken) => await HostProgram.Output(
        _privileged,
        HostProgram.StartInfo(command[0], command[1..]),
        $"{Path.GetFileName(command[0])} {string.Join(' ', command[1..])}",
        cancellationToken).ConfigureAwait(false);

    private static PlannedChange Change(string description, Func<CancellationToken, Task> apply) =>
        StepGuard.Change(description, ChangePrivilege.Elevated, apply);
}
