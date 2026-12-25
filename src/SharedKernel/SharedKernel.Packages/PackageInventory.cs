using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Compares declared packages with what each package manager has installed, and judges the newest stable versions of
/// the installed ones. It reads only: it runs each manager's listing program and never installs, removes, or updates.
/// </summary>
public sealed class PackageInventory
{
    private readonly IProcessRunner _runner;
    private readonly IExecutableResolver _executables;

    /// <summary>Creates an inventory.</summary>
    /// <param name="runner">Runs the listing programs; hosts pass <see cref="BoundedProcessRunner"/>.</param>
    /// <param name="executables">Finds each listing program by name and returns its absolute path.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public PackageInventory(IProcessRunner runner, IExecutableResolver executables)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(executables);
        _runner = runner;
        _executables = executables;
    }

    /// <summary>Gets the lookup of why the program of a manager must not be started, which wins over finding it.</summary>
    internal Func<PackageManagerKind, string?> Unusable { get; init; } = static _ => null;

    /// <summary>Gets whether reading may accept the agreement of a package source, as an apply run does.</summary>
    internal bool AcceptSourceAgreements { get; init; }

    /// <summary>
    /// Plans the declared packages: what is missing or installed at another version than an exact requirement. A manager
    /// whose program is missing or cannot be used is listed in <see cref="PackagePlanReport.MissingTools"/>, a manager whose installed packages
    /// cannot be read gets an error, and the others are still planned.
    /// </summary>
    /// <param name="declared">The declared packages.</param>
    /// <param name="cancellationToken">Cancels the run; cancellation throws.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="declared"/> is <see langword="null"/>.</exception>
    public async Task<PackagePlanReport> Plan(DeclaredPackages declared, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(declared);
        cancellationToken.ThrowIfCancellationRequested();
        var (readers, missing) = Resolve(declared.Managers);
        List<ManagerPlan> managers = [];
        foreach (var (manager, reader) in readers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var requirements = declared.For(manager);
            var installed = await reader.ListInstalled(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            managers.Add(installed.IsFailure
                ? new ManagerPlan(manager, requirements.Count, [], installed.ErrorDetails?.Detail ?? "could not read the installed packages.")
                : new ManagerPlan(manager, requirements.Count, PackagePlanner.Plan(requirements, AsDeclared(manager, requirements, installed.Value)), null));
        }

        return new PackagePlanReport(missing, managers);
    }

    /// <summary>
    /// Judges the newest stable version of each declared, installed package that is not pinned to an exact version
    /// against advisories and <paramref name="minimumAge"/>. Only cargo and npm have release dates; other managers are
    /// listed as unsupported. Every program is found first, and when any is missing nothing is run or contacted;
    /// <paramref name="createSources"/> is called only when there is a package manager to check, and the sources are
    /// disposed before this returns. A manager whose installed list or lookups fail gets an error and no decisions, and
    /// the others are still judged.
    /// </summary>
    /// <param name="declared">The declared packages.</param>
    /// <param name="minimumAge">How long a release must have been public.</param>
    /// <param name="access">Whether the sources may contact the network; <see cref="NetworkAccess.Denied"/> fails every lookup.</param>
    /// <param name="createSources">Creates the sources; hosts pass <see cref="UpdateSources.CreateDefault"/>.</param>
    /// <param name="cancellationToken">Cancels the run; cancellation throws.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    public async Task<PackageUpdatesReport> CheckUpdates(
        DeclaredPackages declared,
        MinimumReleaseAge minimumAge,
        NetworkAccess access,
        Func<UpdateSources> createSources,
        CancellationToken cancellationToken) =>
        await CheckUpdates(declared, minimumAge, access, createSources, includePinned: false, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Judges the newest stable version of each declared package like
    /// <see cref="CheckUpdates(DeclaredPackages, MinimumReleaseAge, NetworkAccess, Func{UpdateSources}, CancellationToken)"/>, and
    /// can include the packages that are pinned to an exact version. A pinned package is judged from its pin, whether it is
    /// installed or not. Nothing is edited.
    /// </summary>
    /// <param name="declared">The declared packages.</param>
    /// <param name="minimumAge">How long a release must have been public.</param>
    /// <param name="access">Whether the sources may contact the network; <see cref="NetworkAccess.Denied"/> fails every lookup.</param>
    /// <param name="createSources">Creates the sources; hosts pass <see cref="UpdateSources.CreateDefault"/>.</param>
    /// <param name="includePinned">Whether packages with an exact version are checked instead of listed in <see cref="ManagerUpdates.Pinned"/>.</param>
    /// <param name="cancellationToken">Cancels the run; cancellation throws.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    public async Task<PackageUpdatesReport> CheckUpdates(
        DeclaredPackages declared,
        MinimumReleaseAge minimumAge,
        NetworkAccess access,
        Func<UpdateSources> createSources,
        bool includePinned,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(minimumAge);
        ArgumentNullException.ThrowIfNull(createSources);

        List<PackageManagerKind> supported = [];
        List<PackageManagerKind> unsupported = [];
        foreach (var manager in declared.Managers)
        {
            (HasReleaseDates(manager) ? supported : unsupported).Add(manager);
        }

        var (readers, missing) = Resolve(supported);
        if (missing.Count > 0 || readers.Count == 0)
        {
            return new PackageUpdatesReport(unsupported, missing, []);
        }

        using var sources = createSources();
        var planner = new UpdatePlanner(sources.Advisories, sources.ReleaseDates, sources.Latest, sources.Time);
        List<ManagerUpdates> managers = [];
        foreach (var (manager, reader) in readers)
        {
            managers.Add(await CheckManager(
                manager, reader, declared.For(manager), includePinned,
                async installed => await Judge(manager, installed, planner, minimumAge, access, cancellationToken).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false));
        }

        return new PackageUpdatesReport(unsupported, [], managers);
    }

    private static bool HasReleaseDates(PackageManagerKind manager) => manager is PackageManagerKind.Cargo or PackageManagerKind.Npm;

    /// <summary>Gives an installed WinGet package the spelling of its declaration, because its identifier compares without case.</summary>
    private static IEnumerable<InstalledPackage> AsDeclared(
        PackageManagerKind manager, IReadOnlyList<PackageRequirement> requirements, IReadOnlyList<InstalledPackage> installed)
    {
        if (manager != PackageManagerKind.Winget)
        {
            return installed;
        }

        var spellings = requirements.ToDictionary(static requirement => requirement.Name.Value, static requirement => requirement.Name, StringComparer.OrdinalIgnoreCase);
        return installed.Select(package => new InstalledPackage(spellings.GetValueOrDefault(package.Name.Value, package.Name), package.Version));
    }

    private static async Task<ManagerUpdates> CheckManager(
        PackageManagerKind manager,
        IPackageReader reader,
        IReadOnlyList<PackageRequirement> declared,
        bool includePinned,
        Func<IReadOnlyList<InstalledPackage>, Task<ManagerUpdates>> judge,
        CancellationToken cancellationToken)
    {
        var installed = await reader.ListInstalled(cancellationToken).ConfigureAwait(false);
        if (installed.IsFailure)
        {
            return new ManagerUpdates(manager, [], [], [], 0, installed.ErrorDetails.Detail);
        }

        var requirements = declared.ToDictionary(static r => r.Name);
        var found = installed.Value.Where(package => requirements.ContainsKey(package.Name)).ToLookup(package => requirements[package.Name].Version is not null);
        var pins = includePinned
            ? declared.Where(static requirement => requirement.Version is not null).Select(static requirement => new InstalledPackage(requirement.Name, requirement.Version!))
            : [];
        var updates = await judge([.. found[false], .. pins]).ConfigureAwait(false);
        return includePinned
            ? updates
            : new ManagerUpdates(
                manager, [.. found[true].Select(package => requirements[package.Name])], updates.NotOnRegistry, updates.Decisions, updates.CheckedCount, updates.Error);
    }

    private static async Task<ManagerUpdates> Judge(
        PackageManagerKind manager,
        IReadOnlyList<InstalledPackage> packages,
        UpdatePlanner planner,
        MinimumReleaseAge minimumAge,
        NetworkAccess access,
        CancellationToken cancellationToken)
    {
        var found = await planner.FindUpdates(manager, packages, access, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return new ManagerUpdates(manager, [], [], [], 0, found.ErrorDetails.Detail);
        }

        var notOnRegistry = found.Value.NotOnRegistry;
        var decisions = await planner.Plan(manager, found.Value.Updates, minimumAge, access, cancellationToken).ConfigureAwait(false);
        return decisions.IsFailure
            ? new ManagerUpdates(manager, [], notOnRegistry, [], 0, decisions.ErrorDetails.Detail)
            : new ManagerUpdates(manager, [], notOnRegistry, decisions.Value, packages.Count - notOnRegistry.Count, null);
    }

    private (List<(PackageManagerKind Manager, IPackageReader Reader)> Readers, List<MissingTool> Missing) Resolve(IEnumerable<PackageManagerKind> managers)
    {
        List<(PackageManagerKind Manager, IPackageReader Reader)> readers = [];
        List<MissingTool> missing = [];
        foreach (var manager in managers)
        {
            var executable = PackageReaders.Executable(manager);
            var unusable = Unusable(manager);
            if (unusable is not null || _executables.Find(executable) is not { } path)
            {
                missing.Add(new MissingTool(manager, executable, unusable));
            }
            else
            {
                readers.Add((manager, PackageReaders.Create(manager, _runner, path, AcceptSourceAgreements)));
            }
        }

        return (readers, missing);
    }
}
