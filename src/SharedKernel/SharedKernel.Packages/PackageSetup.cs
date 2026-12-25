namespace SharedKernel.Packages;

/// <summary>
/// Brings a host to its whole declaration: apt repositories and their index, prerequisite packages, Flatpak remotes, mise
/// tools, the state of Homebrew, the declared packages, snap connections, and PowerShell modules, in this order. A plan reads
/// only. An apply run observes each phase when it begins, so a manager that an earlier phase installed is used by a later one.
/// </summary>
public sealed class PackageSetup
{
    private readonly PackagesConfiguration _configuration;
    private readonly SetupPhases _phases;

    /// <summary>Creates the setup of one host.</summary>
    /// <param name="configuration">The declaration.</param>
    /// <param name="host">The programs, directories, and downloads of the host.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public PackageSetup(PackagesConfiguration configuration, PackageSetupHost host)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(host);
        _configuration = configuration;
        _phases = new SetupPhases(configuration, host);
    }

    /// <summary>
    /// Creates the read-only inventory of the declared packages with the programs that the declaration selects. It runs only
    /// the lookups that this selection needs.
    /// </summary>
    /// <param name="cancellationToken">Cancels the lookups.</param>
    /// <returns>The inventory.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<PackageInventory> Inventory(CancellationToken cancellationToken) =>
        _phases.Inventory(await _phases.SelectPrograms(cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Lists every pending step and package change. A phase or a manager that cannot be read is reported, and the others are
    /// still listed. Nothing runs elevated, and nothing is downloaded.
    /// </summary>
    /// <param name="cancellationToken">Cancels the observation.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<PackageSetupPlan> Plan(CancellationToken cancellationToken) =>
        await Plan(_configuration.Packages, static _ => true, cancellationToken).ConfigureAwait(false);

    /// <summary>Lists the pending steps and package changes of one manager, and only of the phases that prepare or use it.</summary>
    /// <param name="manager">The package manager.</param>
    /// <param name="cancellationToken">Cancels the observation.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<PackageSetupPlan> Plan(PackageManagerKind manager, CancellationToken cancellationToken) =>
        await Plan(_configuration.Packages.Only(manager), phase => phase.Prepares == manager || phase.Uses == manager, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Applies the pending steps and package changes of each phase, then plans again. A failed or refused one does not stop
    /// later ones, except that packages wait for the sources of their own manager.
    /// </summary>
    /// <param name="allowElevation">Whether steps and changes may run through <c>sudo</c>; without it they are refused.</param>
    /// <param name="cancellationToken">Cancels the run before the next change.</param>
    /// <returns>The attempts and the remaining plan.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<PackageSetupReport> Apply(bool allowElevation, CancellationToken cancellationToken)
    {
        var run = new SetupPhaseRun(allowElevation);
        var programs = await _phases.SelectPrograms(cancellationToken).ConfigureAwait(false);
        var phases = _phases.Phases(programs);
        foreach (var phase in phases.Where(static phase => phase.Kind < PackageSetupPhase.Packages))
        {
            await run.Apply(phase, cancellationToken).ConfigureAwait(false);
        }

        // WHY: The npm that mise selects can exist only after the tools phase.
        programs = await _phases.SelectPrograms(cancellationToken).ConfigureAwait(false);
        var installer = new ReadyPackageInstaller(_phases.Installer(programs), run.Unready);
        var packages = await new PackageConvergence(_phases.Inventory(programs, acceptAgreements: true)).Run(
            _configuration.Packages,
            apply: true,
            new PackageApplyPorts(installer, SystemPackageInstaller.Classify, installer, (_, _) => allowElevation),
            cancellationToken).ConfigureAwait(false);
        foreach (var phase in phases.Where(static phase => phase.Kind > PackageSetupPhase.Packages))
        {
            await run.Apply(phase, cancellationToken).ConfigureAwait(false);
        }

        return new PackageSetupReport(run.Executions, packages.Changes, await Plan(cancellationToken).ConfigureAwait(false));
    }

    private async Task<PackageSetupPlan> Plan(DeclaredPackages declared, Func<SetupPhase, bool> selected, CancellationToken cancellationToken)
    {
        var programs = await _phases.SelectPrograms(cancellationToken).ConfigureAwait(false);
        List<PackageSetupStep> steps = [];
        List<PackageSetupProblem> problems = [];
        List<string> undeclared = [];
        foreach (var phase in _phases.Phases(programs).Where(selected))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observation = await phase.Observe(cancellationToken).ConfigureAwait(false);
            steps.AddRange(observation.Steps.Select(phase.Describe));
            undeclared.AddRange(observation.Undeclared);
            problems.AddRange(observation.Problems.Select(problem => new PackageSetupProblem(phase.Kind, problem)));
        }

        var packages = await _phases.Inventory(programs).Plan(declared, cancellationToken).ConfigureAwait(false);
        return new PackageSetupPlan(steps, problems, packages) { UndeclaredHomebrewPackages = undeclared.AsReadOnly() };
    }
}
