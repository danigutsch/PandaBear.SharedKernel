using System.Runtime.Versioning;
using System.Text;
using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Makes the OpenSSH server of Debian or Ubuntu listen through a systemd socket on a declared port, with the settings of the repository, and
/// only while the account has an authorized key. The server checks the settings before they are installed. A change that fails is undone as a
/// whole, and a plan reports a change until <c>sshd -t</c> accepted the installed files and the socket started with them. It does not install
/// the server.
/// </summary>
public sealed class SshListenerStep : IConvergenceStep
{
    private readonly SshListenerDeclaration _declaration;
    private readonly string _root;
    private readonly string _home;
    private readonly string? _runtimeDirectory;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The listener. From a file it must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on it.</param>
    /// <param name="root">
    /// The absolute repository root that the hardening file is below, with its symbolic links resolved by the caller. A path that still has one
    /// blocks the step.
    /// </param>
    /// <param name="home">The absolute home directory of the declared account, which runs the step.</param>
    /// <param name="runtimeDirectory">
    /// The private runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), where files wait until root copies them. A change is blocked
    /// without one.
    /// </param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs the programs that change the host with administrator rights: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid, or a directory is not absolute.</exception>
    public SshListenerStep(
        SshListenerDeclaration declaration, string root, string home, string? runtimeDirectory, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(Path.IsPathFullyQualified(root) ? null : "The repository root must be an absolute path.", nameof(root));
        _declaration = declaration;
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _home = HomeDescent.Normalize(home);
        _runtimeDirectory = runtimeDirectory;
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>
    /// Gets how long a canceled apply can need to give up its running command and to restore the previous state. A program that ends itself after
    /// a cancellation waits at least this long, because the host could be left without a listener otherwise.
    /// </summary>
    public static TimeSpan LongestCancellation => SshListenerPrograms.DefaultLimit * 3;

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <summary>Gets how long one command of root may run, which only a test changes.</summary>
    internal TimeSpan CommandLimit { get; init; } = SshListenerPrograms.DefaultLimit;

    private SshListenerPrograms Programs => new(_observer, _privileged, CommandLimit);

    /// <inheritdoc />
    public string Name => "ssh-listener";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken ct) => await StepGuard.Observe(async () =>
        OperatingSystem.IsLinux() && Directory.Exists(Path.Join(SystemRoot, "run/systemd/system"))
            ? await ObserveLinux(ct).ConfigureAwait(false)
            : StepObservation.Blocked("systemd does not run on this host, and the SSH listener is a systemd socket.")).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private async Task<StepObservation> ObserveLinux(CancellationToken ct)
    {
        var source = await TrustedSource.Read(_root, RepositoryPath.Parse(_declaration.Hardening), ct).ConfigureAwait(false);
        var rendered = SshListenerFiles.Render(_declaration, TemplateText.Decode(source.Span), _home);
        SystemFile.RequireDirectories(SystemRoot, SshListenerFiles.Accepted);
        List<SshSystemFile> files = [];
        foreach (var (path, content) in rendered)
        {
            SystemFile.RequireDirectories(SystemRoot, path);
            var previous = await InstalledFile.ReadSystem(Path.Join(SystemRoot, path), ct).ConfigureAwait(false);
            if (previous is not null)
            {
                await SystemFile.RequireRoot(_observer, SystemRoot, path, ct).ConfigureAwait(false);
            }

            SshSystemFile file = new(path, Encoding.UTF8.GetBytes(content), previous);
            if (file.IsForeign && InstalledFile.Status(Path.Join(SystemRoot, file.Backup)) is not null)
            {
                throw new InvalidOperationException($"Another program wrote {file.Path}, and {file.Backup} already exists. Move one of them away.");
            }

            files.Add(file);
        }

        var accepted = Encoding.UTF8.GetBytes(SshListenerFiles.Digest(rendered));
        SshListenerPlan plan = new(files[0].Content, [.. files.Where(static file => !file.IsInstalled)], accepted);

        // WHY: The files are prepared without a server too, so one that is installed later never runs without them.
        if (File.Exists(Path.Join(SystemRoot, SshListenerPrograms.Server)))
        {
            plan = await WithUnits(plan, rendered[0].Content, ct).ConfigureAwait(false);
        }

        if (plan is { Files: [], NeedsReload: false, Target: SshListenerTarget.Unchanged })
        {
            return StepObservation.Satisfied();
        }

        SshListenerChange change = new(plan, Programs, SystemRoot, _runtimeDirectory);
        _ = change.RequirePrivateDirectory();
        return StepObservation.Changes([StepGuard.Change(plan.Describe(_declaration), ChangePrivilege.Elevated, change.Apply)]);
    }

    [SupportedOSPlatform("linux")]
    private async Task<SshListenerPlan> WithUnits(SshListenerPlan plan, string hardening, CancellationToken ct)
    {
        var socket = await Programs.State(SshListenerPrograms.Socket, ct).ConfigureAwait(false);
        var service = await Programs.State(SshListenerPrograms.Service, ct).ConfigureAwait(false);
        if (!socket.IsLoaded)
        {
            throw new InvalidOperationException($"systemd has no unit {SshListenerPrograms.Socket}. The step needs the OpenSSH server of Debian or Ubuntu.");
        }

        var needsReload = plan.Files.Length > 0 || socket.NeedsReload || service.NeedsReload;
        SshLogin login = new(_declaration.Account, _home, SystemRoot);
        var isOff = !socket.IsOn && !service.IsOn;
        bool isRight;
        SshListenerTarget target;
        if (await login.HasKey(ct).ConfigureAwait(false))
        {
            target = SshListenerTarget.Listening;
            isRight = !needsReload && socket.IsActive && socket.IsEnabled && await IsAccepted(plan, ct).ConfigureAwait(false);
        }
        else
        {
            if (needsReload || !isOff)
            {
                await login.RequireNoOtherWay(hardening, ct).ConfigureAwait(false);
            }

            target = SshListenerTarget.Off;
            isRight = isOff;
        }

        return plan with
        {
            Units = [(SshListenerPrograms.Socket, socket), (SshListenerPrograms.Service, service)],
            NeedsReload = needsReload,
            Target = isRight ? SshListenerTarget.Unchanged : target,
        };
    }

    [SupportedOSPlatform("linux")]
    private async Task<bool> IsAccepted(SshListenerPlan plan, CancellationToken ct)
    {
        var recorded = await InstalledFile.ReadSystem(Path.Join(SystemRoot, SshListenerFiles.Accepted), ct).ConfigureAwait(false);
        return recorded is not null && recorded.Content.Span.SequenceEqual(plan.Accepted.Span);
    }
}
