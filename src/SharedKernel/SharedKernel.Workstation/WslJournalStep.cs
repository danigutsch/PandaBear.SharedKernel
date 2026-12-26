using System.Runtime.Versioning;
using System.Text;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Gives systemd-journald of a WSL distribution the declared limits with a file of its own, and starts it again. It stops when another file
/// overrides a limit or another program wrote the file. When the limits are not in effect afterwards, the previous state comes back.
/// </summary>
public sealed class WslJournalStep : IConvergenceStep
{
    private const string FilePath = "/etc/systemd/journald.conf.d/90-sharedkernel-workstation.conf";
    private const string Receipt = "/var/lib/sharedkernel-workstation/wsl-journal.accepted";
    private const string Header = "# Written by the wsl-journal step of SharedKernel.Workstation. Changes by hand are replaced.\n";
    private const string Service = "systemd-journald.service";

    private static readonly string[] Restart = ["/usr/bin/systemctl", "restart", Service];

    private readonly WslDeclaration _declaration;
    private readonly string? _runtimeDirectory;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The limits. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.</param>
    /// <param name="runtimeDirectory">The private runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), where files wait until root copies them.</param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs the programs that change the host: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid or has no limit.</exception>
    public WslJournalStep(WslDeclaration declaration, string? runtimeDirectory, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem ?? (declaration.Journal.Count == 0 ? "journal must have at least one limit." : null), nameof(declaration));
        _declaration = declaration;
        _runtimeDirectory = runtimeDirectory;
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "wsl-journal";

    private SshListenerPrograms Programs => new(_observer, _privileged, SshListenerPrograms.DefaultLimit);

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        OperatingSystem.IsLinux()
            ? await ObserveLinux(cancellationToken).ConfigureAwait(false)
            : StepObservation.Blocked("This step runs in a WSL distribution.")).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private async Task<StepObservation> ObserveLinux(CancellationToken cancellationToken)
    {
        await WslHost.Require(SystemRoot, cancellationToken).ConfigureAwait(false);
        var text = Header + "[Journal]\n" + string.Concat(_declaration.Journal.OrderBy(static limit => limit.Key, StringComparer.Ordinal).Select(static limit => $"{limit.Key}={limit.Value}\n"));
        var content = Encoding.UTF8.GetBytes(text);
        var receipt = Encoding.UTF8.GetBytes(AuthorizedKeysText.Digest(content) + "\n");
        var file = await SystemFile.Read(_observer, SystemRoot, FilePath, _ => content, cancellationToken).ConfigureAwait(false);
        if (file.Previous is { } previous && !previous.Content.Span.StartsWith(Encoding.UTF8.GetBytes(Header)))
        {
            throw new InvalidOperationException($"Another program wrote {FilePath}. Move it away first.");
        }

        var differences = await Differences(cancellationToken).ConfigureAwait(false);
        SystemFile.RequireDirectories(SystemRoot, Receipt);
        var accepted = await InstalledFile.ReadSystem(Path.Join(SystemRoot, Receipt), cancellationToken).ConfigureAwait(false);
        var isAccepted = accepted is not null && accepted.Content.Span.SequenceEqual(receipt);
        if (differences.Length == 0 && (file.Previous is null || (file.IsInstalled && isAccepted)))
        {
            return StepObservation.Satisfied();
        }

        if (differences.Length > 0 && file.IsInstalled)
        {
            throw Overridden(differences);
        }

        _ = StagingDirectory.Require(_runtimeDirectory);
        SystemFilesChange change = new(file.IsInstalled ? [] : [file], Programs, SystemRoot, _runtimeDirectory)
        {
            Activate = Activate,
            Reactivation = [Restart],
            Receipt = (Receipt, receipt),
        };
        return StepObservation.Changes([StepGuard.Change(
            $"{(file.IsInstalled ? string.Empty : file.Description + "; ")}restart {Service}", ChangePrivilege.Elevated, change.Apply)]);
    }

    private async Task Activate(CancellationToken cancellationToken)
    {
        var differences = await Differences(cancellationToken).ConfigureAwait(false);
        if (differences.Length > 0)
        {
            throw Overridden(differences);
        }

        await Programs.Run(Restart, cancellationToken).ConfigureAwait(false);
        await Programs.Run(["/usr/bin/systemctl", "is-active", "--quiet", Service], cancellationToken).ConfigureAwait(false);
    }

    private async Task<string[]> Differences(CancellationToken cancellationToken) =>
        JournalLimits.Differences(_declaration.Journal, await JournalLimits.Effective(_observer, SystemRoot, cancellationToken).ConfigureAwait(false));

    private static InvalidOperationException Overridden(string[] names) =>
        new($"Another file of journald.conf.d that systemd reads later sets {string.Join(", ", names)}. Remove it from that file first.");
}
