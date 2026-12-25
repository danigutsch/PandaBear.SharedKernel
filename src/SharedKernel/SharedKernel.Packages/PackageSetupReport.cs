namespace SharedKernel.Packages;

/// <summary>The attempts of an apply run and the plan made afterwards.</summary>
public sealed class PackageSetupReport
{
    /// <summary>Creates a report.</summary>
    internal PackageSetupReport(IEnumerable<PackageSetupStepExecution> steps, IReadOnlyList<PackageChangeExecution> packages, PackageSetupPlan remaining)
    {
        Steps = Array.AsReadOnly(steps.ToArray());
        Packages = packages;
        Remaining = remaining;
    }

    /// <summary>Gets one record for each step that was pending when its phase began, in order.</summary>
    public IReadOnlyList<PackageSetupStepExecution> Steps { get; }

    /// <summary>Gets one record for each package change that was pending after the phases before the packages.</summary>
    public IReadOnlyList<PackageChangeExecution> Packages { get; }

    /// <summary>Gets the plan made from a new observation after the last attempt.</summary>
    public PackageSetupPlan Remaining { get; }

    /// <summary>Gets whether every attempt succeeded and the new observation matches the declaration.</summary>
    public bool IsComplete => Steps.All(static step => step.Outcome == PackageChangeOutcome.Applied)
        && Packages.All(static change => change.Outcome == PackageChangeOutcome.Applied)
        && Remaining is { IsComplete: true, PendingCount: 0 };
}
