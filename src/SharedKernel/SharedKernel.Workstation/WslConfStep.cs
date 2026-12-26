using System.Runtime.Versioning;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Sets the declared keys of <c>/etc/wsl.conf</c> and keeps every other line. The first change keeps the present file beside the new one. WSL
/// reads the file when the distribution starts, so a change needs a restart of the distribution, which the step does not do.
/// </summary>
public sealed class WslConfStep : IConvergenceStep
{
    private const string FilePath = "/etc/wsl.conf";

    private readonly WslDeclaration _declaration;
    private readonly string? _runtimeDirectory;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The keys. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.</param>
    /// <param name="runtimeDirectory">The private runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), where files wait until root copies them.</param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs the programs that change the host: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid or has no key.</exception>
    public WslConfStep(WslDeclaration declaration, string? runtimeDirectory, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem ?? (declaration.Conf.Count == 0 ? "conf must have at least one section." : null), nameof(declaration));
        _declaration = declaration;
        _runtimeDirectory = runtimeDirectory;
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "wsl-conf";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        OperatingSystem.IsLinux()
            ? await ObserveLinux(cancellationToken).ConfigureAwait(false)
            : StepObservation.Blocked("This step runs in a WSL distribution.")).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private async Task<StepObservation> ObserveLinux(CancellationToken cancellationToken)
    {
        await WslHost.Require(SystemRoot, cancellationToken).ConfigureAwait(false);
        var file = await SystemFile.Read(_observer, SystemRoot, FilePath, Desired, cancellationToken).ConfigureAwait(false);
        if (file.IsInstalled)
        {
            return StepObservation.Satisfied();
        }

        file = file with { KeepsPrevious = file.Previous is not null && InstalledFile.Status(Path.Join(SystemRoot, file.Backup)) is null };
        _ = StagingDirectory.Require(_runtimeDirectory);
        SystemFilesChange change = new([file], new SshListenerPrograms(_observer, _privileged, SshListenerPrograms.DefaultLimit), SystemRoot, _runtimeDirectory);
        var keys = string.Join(", ", _declaration.Conf.SelectMany(static section => section.Value.Select(key => $"{section.Key}.{key.Key}={key.Value}")));
        return StepObservation.Changes([StepGuard.Change($"set {keys}: {file.Description}; restart the distribution to use it", ChangePrivilege.Elevated, change.Apply)]);
    }

    private ReadOnlyMemory<byte> Desired(InstalledFile? previous)
    {
        var text = previous is null ? string.Empty : TemplateText.Decode(previous.Content.Span);
        foreach (var (section, keys) in _declaration.Conf)
        {
            foreach (var (key, value) in keys)
            {
                text = WslConfText.Set(text, section, key, value);
            }
        }

        return TemplateText.Utf8.GetBytes(text);
    }
}
