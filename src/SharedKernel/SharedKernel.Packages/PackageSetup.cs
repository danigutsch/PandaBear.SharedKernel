using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// Brings a host to its whole declaration in the order of <see cref="PackageSetupPhase"/>: first everything that runs elevated,
/// then, after <c>sudo</c> forgot its cached credentials, everything that the account installs for itself. A plan reads only. An
/// apply run observes each phase when it begins, so a manager that an earlier phase installed is used by a later one.
/// </summary>
public sealed class PackageSetup
{
    private readonly PackagesConfiguration _configuration;
    private readonly SetupPhases _phases;
    private readonly string _repositoryRoot;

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
        _repositoryRoot = host.RepositoryRoot;
    }

    /// <summary>Returns the phase that installs the packages of <paramref name="manager"/>.</summary>
    /// <param name="manager">The package manager.</param>
    /// <returns><see cref="PackageSetupPhase.SystemPackages"/> or <see cref="PackageSetupPhase.AccountPackages"/>.</returns>
    public static PackageSetupPhase PhaseOf(PackageManagerKind manager) =>
        manager is PackageManagerKind.Apt or PackageManagerKind.Flatpak or PackageManagerKind.Snap ? PackageSetupPhase.SystemPackages : PackageSetupPhase.AccountPackages;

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
    /// <exception cref="InvalidOperationException">
    /// Another account can change a declared key file or the Nix archive of the repository, as <see cref="PackagesConfiguration.Read"/> describes,
    /// or a link is on its path. No program was started.
    /// </exception>
    /// <exception cref="IOException">Such a file or a directory above it cannot be inspected. No program was started.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to such a file is denied. No program was started.</exception>
    public async Task<PackageSetupPlan> Plan(CancellationToken cancellationToken) =>
        await Plan(HomebrewUpgradeCheck.WithoutChanges, cancellationToken).ConfigureAwait(false);

    /// <summary>Plans like <see cref="Plan(CancellationToken)"/>, and reads the available Homebrew upgrades only when <paramref name="upgrades"/> says so.</summary>
    internal async Task<PackageSetupPlan> Plan(HomebrewUpgradeCheck upgrades, CancellationToken cancellationToken)
    {
        await RequireTrustedFiles(cancellationToken).ConfigureAwait(false);
        return await PlanAll(upgrades, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists the pending steps and package changes of one manager, and only of the phases that prepare or use it.</summary>
    /// <param name="manager">The package manager.</param>
    /// <param name="cancellationToken">Cancels the observation.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="InvalidOperationException">A file of the repository is refused as in <see cref="Plan(CancellationToken)"/>. No program was started.</exception>
    /// <exception cref="IOException">Such a file or a directory above it cannot be inspected. No program was started.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to such a file is denied. No program was started.</exception>
    public async Task<PackageSetupPlan> Plan(PackageManagerKind manager, CancellationToken cancellationToken)
    {
        await RequireTrustedFiles(cancellationToken).ConfigureAwait(false);
        return await Plan(
            _configuration.Packages.Only(manager), phase => phase.Prepares == manager || phase.Uses == manager, HomebrewUpgradeCheck.WithoutChanges, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Applies the pending steps and package changes of each phase, then plans again. A failed or refused one does not stop
    /// later ones, except that packages wait for the sources of their own manager, and that nothing of the account is started
    /// when <c>sudo</c> does not forget the credentials that the elevated steps, a Homebrew that may start it, or a setup command used; the remaining plan then covers only the elevated phases.
    /// A canceled run also makes <c>sudo</c> forget them.
    /// </summary>
    /// <param name="allowElevation">Whether steps and changes may run through <c>sudo</c>; without it they are refused.</param>
    /// <param name="cancellationToken">Cancels the run before the next change.</param>
    /// <returns>The attempts and the remaining plan.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="InvalidOperationException">
    /// The run was canceled or failed, and <c>sudo</c> did not forget the credentials that elevated work used, or a file of the repository is
    /// refused as in <see cref="Plan(CancellationToken)"/> and no program was started.
    /// </exception>
    /// <exception cref="IOException">A file of the repository or a directory above it cannot be inspected. No program was started.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to a file of the repository is denied. No program was started.</exception>
    public async Task<PackageSetupReport> Apply(bool allowElevation, CancellationToken cancellationToken) =>
        await Apply(allowElevation, HomebrewUpgradeCheck.AfterApply, cancellationToken).ConfigureAwait(false);

    /// <summary>Applies like <see cref="Apply(bool, CancellationToken)"/>, and reads the available Homebrew upgrades afterwards only when <paramref name="upgrades"/> says so.</summary>
    internal async Task<PackageSetupReport> Apply(bool allowElevation, HomebrewUpgradeCheck upgrades, CancellationToken cancellationToken)
    {
        await RequireTrustedFiles(cancellationToken).ConfigureAwait(false);
        var run = new SetupPhaseRun(allowElevation);
        var system = _phases.SystemPrograms;
        List<PackageChangeExecution> packages = [];
        var ended = await run.Elevated(
            async () =>
            {
                await ApplyPhases(run, system, PackageSetupPhase.Sources, PackageSetupPhase.Remotes, cancellationToken).ConfigureAwait(false);
                packages.AddRange(await Install(run, system, PackageSetupPhase.SystemPackages, allowElevation, cancellationToken).ConfigureAwait(false));
                await ApplyPhases(run, system, PackageSetupPhase.Connections, PackageSetupPhase.Nix, cancellationToken).ConfigureAwait(false);
            },
            _phases.EndElevation).ConfigureAwait(false);
        if (!ended)
        {
            return new PackageSetupReport(run.Executions, packages.AsReadOnly(), await PlanElevated(run, cancellationToken).ConfigureAwait(false));
        }

        return new PackageSetupReport(
            run.Executions,
            packages.AsReadOnly(),
            await ApplyForAccount(run, packages, cancellationToken).ConfigureAwait(false)
                ? await PlanAll(upgrades, cancellationToken).ConfigureAwait(false)
                : await PlanElevated(run, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Makes <c>sudo</c> forget the credentials that an earlier <see cref="Apply(bool, CancellationToken)"/> could not make it forget.</summary>
    internal async Task<Result> EndElevation(CancellationToken cancellationToken) => await _phases.EndElevation(cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Requires before the first program that no other account can change a file that an elevated step installs. The step reads the file under the
    /// same rule again.
    /// </summary>
    private async Task RequireTrustedFiles(CancellationToken cancellationToken)
    {
        foreach (var file in _configuration.Setup.RepositoryFiles)
        {
            await RepositoryFile.RequireTrusted(_repositoryRoot, file, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<PackageSetupPlan> PlanAll(HomebrewUpgradeCheck upgrades, CancellationToken cancellationToken) =>
        await Plan(_configuration.Packages, static _ => true, upgrades, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Runs the phases after <see cref="PackageSetupPhase.Elevation"/>. The programs are selected again before Homebrew and the
    /// packages, because the npm that mise selects can exist only after the tools phase, and a setup command can install Homebrew. A Homebrew that may
    /// start <c>sudo</c> or a setup command can leave credentials, which <c>sudo</c> forgets before the next program that the account can replace.
    /// </summary>
    /// <returns>Whether <c>sudo</c> has no credentials, so that a program of the account can start.</returns>
    private async Task<bool> ApplyForAccount(SetupPhaseRun run, List<PackageChangeExecution> packages, CancellationToken cancellationToken)
    {
        var programs = await _phases.SelectPrograms(cancellationToken).ConfigureAwait(false);
        var ended = await run.Elevated(
            async () => await ApplyPhases(run, programs, PackageSetupPhase.Tools, PackageSetupPhase.BeforePackages, cancellationToken).ConfigureAwait(false),
            _phases.EndCommands).ConfigureAwait(false);
        if (!ended)
        {
            return false;
        }

        programs = await _phases.SelectPrograms(cancellationToken).ConfigureAwait(false);
        ended = await run.Elevated(
            async () => await ApplyPhases(run, programs, PackageSetupPhase.Homebrew, PackageSetupPhase.Homebrew, cancellationToken).ConfigureAwait(false),
            _phases.EndHomebrew).ConfigureAwait(false);
        if (!ended)
        {
            return false;
        }

        ended = await run.Elevated(
            async () => packages.AddRange(
                await Install(run, programs, PackageSetupPhase.AccountPackages, allowElevation: false, cancellationToken).ConfigureAwait(false)),
            _phases.EndHomebrew).ConfigureAwait(false);
        return ended && await run.Elevated(
            async () => await ApplyPhases(run, programs, PackageSetupPhase.Modules, PackageSetupPhase.AfterPackages, cancellationToken).ConfigureAwait(false),
            _phases.EndCommands).ConfigureAwait(false);
    }

    /// <summary>Plans only what root installs, because a program of the account must not start while <c>sudo</c> still has its credentials.</summary>
    /// <exception cref="InvalidOperationException">The run was canceled, so no report can say that the credentials stay.</exception>
    private async Task<PackageSetupPlan> PlanElevated(SetupPhaseRun run, CancellationToken cancellationToken)
    {
        try
        {
            var plan = await Plan(
                _phases.SystemPrograms, _configuration.Packages.In(PackageSetupPhase.SystemPackages), static phase => phase.Kind < PackageSetupPhase.Elevation, HomebrewUpgradeCheck.Skip, cancellationToken).ConfigureAwait(false);
            var unread = new PackageSetupProblem(PackageSetupPhase.Elevation, "the tools and packages of the account were not read, because sudo still has its cached credentials.");
            return new PackageSetupPlan([.. plan.Steps], [.. plan.Problems, unread], plan.Packages);
        }
        catch (OperationCanceledException exception)
        {
            throw SetupPhaseRun.CredentialsStay(run.Executions[^1].Detail, exception);
        }
    }

    private async Task ApplyPhases(SetupPhaseRun run, PackagePrograms programs, PackageSetupPhase first, PackageSetupPhase last, CancellationToken cancellationToken)
    {
        foreach (var phase in _phases.Phases(programs, HomebrewUpgradeCheck.Skip).Where(phase => phase.Kind >= first && phase.Kind <= last))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await run.Apply(phase, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<IReadOnlyList<PackageChangeExecution>> Install(
        SetupPhaseRun run, PackagePrograms programs, PackageSetupPhase phase, bool allowElevation, CancellationToken cancellationToken)
    {
        var installer = new ReadyPackageInstaller(_phases.Installer(programs), run.Unready);
        var report = await new PackageConvergence(_phases.Inventory(programs, acceptAgreements: true)).Run(
            programs.Applicable(_configuration.Packages.In(phase)),
            apply: true,
            new PackageApplyPorts(installer, SystemPackageInstaller.Classify, installer, (_, _) => allowElevation),
            cancellationToken).ConfigureAwait(false);
        return report.Changes;
    }

    private async Task<PackageSetupPlan> Plan(
        DeclaredPackages declared, Func<SetupPhase, bool> selected, HomebrewUpgradeCheck upgrades, CancellationToken cancellationToken) =>
        await Plan(await _phases.SelectPrograms(cancellationToken).ConfigureAwait(false), declared, selected, upgrades, cancellationToken).ConfigureAwait(false);

    private async Task<PackageSetupPlan> Plan(
        PackagePrograms programs, DeclaredPackages declared, Func<SetupPhase, bool> selected, HomebrewUpgradeCheck upgrades, CancellationToken cancellationToken)
    {
        List<PackageSetupStep> steps = [];
        List<PackageSetupProblem> problems = [];
        var homebrew = SetupObservation.Nothing;
        string? excludedOwner = null;
        if (programs.SearchPathProblem is { } searchPaths)
        {
            problems.Add(new PackageSetupProblem(PackageSetupPhase.Tools, searchPaths));
        }

        foreach (var phase in _phases.Phases(programs, upgrades).Where(selected))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observation = await phase.Observe(cancellationToken).ConfigureAwait(false);
            steps.AddRange(observation.Steps.Select(phase.Describe));
            homebrew = phase.Kind == PackageSetupPhase.Homebrew ? observation : homebrew;
            excludedOwner ??= phase.Kind == PackageSetupPhase.Homebrew ? programs.ExcludedHomebrewOwner : null;
            problems.AddRange(observation.Problems.Select(problem => new PackageSetupProblem(phase.Kind, problem)));
        }

        var packages = await _phases.Inventory(programs).Plan(programs.Applicable(declared), cancellationToken).ConfigureAwait(false);
        return new PackageSetupPlan(steps, problems, packages)
        {
            UndeclaredHomebrewPackages = homebrew.Undeclared,
            HomebrewUpgrades = homebrew.Upgrades,
            HomebrewUpgradesNotice = homebrew.UpgradesNotice,
            ExcludedHomebrewOwner = excludedOwner,
        };
    }
}
