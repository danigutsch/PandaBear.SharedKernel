using System.Runtime.Versioning;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Creates the declared marker files as root when they are missing: empty, and with the permissions <c>0644</c>. A present file of root counts as
/// the marker and is never changed.
/// </summary>
public sealed class MarkerFilesStep : IConvergenceStep
{
    private readonly MarkerFilesDeclaration _declaration;
    private readonly string? _runtimeDirectory;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The files. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.</param>
    /// <param name="runtimeDirectory">The private runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), where files wait until root copies them.</param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs the programs that change the host: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public MarkerFilesStep(MarkerFilesDeclaration declaration, string? runtimeDirectory, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _runtimeDirectory = runtimeDirectory;
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "marker-files";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        OperatingSystem.IsLinux()
            ? await ObserveLinux(cancellationToken).ConfigureAwait(false)
            : StepObservation.Blocked("This step needs Linux.")).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private async Task<StepObservation> ObserveLinux(CancellationToken cancellationToken)
    {
        List<SystemFile> missing = [];
        foreach (var path in _declaration.Paths)
        {
            if (!await SystemFile.RequireProtected(_observer, SystemRoot, path, cancellationToken).ConfigureAwait(false))
            {
                missing.Add(new SystemFile(path, ReadOnlyMemory<byte>.Empty, null, HasRightAccess: false));
            }
        }

        if (missing.Count == 0)
        {
            return StepObservation.Satisfied();
        }

        _ = StagingDirectory.Require(_runtimeDirectory);
        SystemFilesChange change = new(missing, new(_observer, _privileged, SshListenerPrograms.DefaultLimit), SystemRoot, _runtimeDirectory);
        var description = string.Join("; ", missing.Select(static file => $"create the empty file {file.Path}"));
        return StepObservation.Changes([StepGuard.Change(description, ChangePrivilege.Elevated, change.Apply)]);
    }
}
