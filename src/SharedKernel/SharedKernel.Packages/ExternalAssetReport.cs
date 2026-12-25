namespace SharedKernel.Packages;

/// <summary>The attempts of an apply run and the plan made afterwards.</summary>
public sealed class ExternalAssetReport
{
    /// <summary>Creates a report.</summary>
    internal ExternalAssetReport(IEnumerable<ExternalAssetOutcome> outcomes, ExternalAssetPlan remaining)
    {
        Outcomes = Array.AsReadOnly(outcomes.ToArray());
        Remaining = remaining;
    }

    /// <summary>Gets one outcome for each asset that was pending, in plan order.</summary>
    public IReadOnlyList<ExternalAssetOutcome> Outcomes { get; }

    /// <summary>Gets the plan made from the installed state after the last attempt.</summary>
    public ExternalAssetPlan Remaining { get; }

    /// <summary>Gets whether every declared asset is installed as pinned.</summary>
    public bool IsComplete => Remaining.Pending.Count == 0;
}
