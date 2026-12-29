namespace SharedKernel.Packages;

/// <summary>What a host needs to match its declaration, observed without changing anything.</summary>
public sealed class PackageSetupPlan
{
    /// <summary>Creates the plan.</summary>
    internal PackageSetupPlan(IEnumerable<PackageSetupStep> steps, IEnumerable<PackageSetupProblem> problems, PackagePlanReport packages)
    {
        Steps = Array.AsReadOnly(steps.ToArray());
        Problems = Array.AsReadOnly(problems.ToArray());
        Packages = packages;
    }

    /// <summary>Gets the pending steps, in the order in which they run.</summary>
    public IReadOnlyList<PackageSetupStep> Steps { get; }

    /// <summary>Gets what could not be determined or must be resolved by the user.</summary>
    public IReadOnlyList<PackageSetupProblem> Problems { get; }

    /// <summary>Gets the plan of the declared packages.</summary>
    public PackagePlanReport Packages { get; }

    /// <summary>
    /// Gets the Homebrew formulae installed on request and the casks that the declaration does not name, ordered by name. They are
    /// information: nothing removes them, and they do not count as pending.
    /// </summary>
    public IReadOnlyList<string> UndeclaredHomebrewPackages { get; internal init; } = [];

    /// <summary>
    /// Gets the account of <c>brew.excludedOwner</c> when it owns the Homebrew prefix, or <see langword="null"/>. The declared Homebrew packages are
    /// then left out of the plan, which is information and not a problem.
    /// </summary>
    public string? ExcludedHomebrewOwner { get; internal init; }

    /// <summary>
    /// Gets the installed Homebrew packages with a newer version, ordered by name, when <c>brew.reportOutdated</c> is set. They are information:
    /// nothing upgrades them, and they do not count as pending.
    /// </summary>
    public IReadOnlyList<string> HomebrewUpgrades { get; internal init; } = [];

    /// <summary>Gets why <see cref="HomebrewUpgrades"/> could not be read, or <see langword="null"/>. It is a notice, not a problem of the host.</summary>
    public string? HomebrewUpgradesNotice { get; internal init; }

    /// <summary>Gets whether every phase and every installed list was read, so the pending changes are the whole answer.</summary>
    public bool IsComplete => Problems.Count == 0 && Packages.IsComplete;

    /// <summary>Gets how many steps and package changes are pending.</summary>
    public int PendingCount => Steps.Count + Packages.ChangeCount;
}
