namespace SharedKernel.Inventory.Tool;

/// <summary>The facts that decide where one service runs, after their vocabulary has been checked.</summary>
internal sealed class PlacementFacts
{
    /// <summary>Gets the one physical fact that leaves no choice, or <see langword="null"/>.</summary>
    public string? Pin { get; init; }

    /// <summary>Gets the kind of add-on the service ships as on the appliance, or <see langword="null"/>.</summary>
    public string? Addon { get; init; }

    /// <summary>Gets <c>primary</c> or <c>secondary</c>.</summary>
    public string Role { get; init; } = PlacementVocabulary.Primary;

    /// <summary>Gets the host that a decided but not yet executed move names, or <see langword="null"/>.</summary>
    public string? PendingMove { get; init; }

    /// <summary>Gets a value indicating whether the household is locked out, or unpaged, while the service is down.</summary>
    public bool Essential { get; init; }

    /// <summary>Gets a value indicating whether the default host streams its replica to the storage host.</summary>
    public bool ReplicationPrimary { get; init; }

    /// <summary>Gets a value indicating whether the service belongs with the radio, the broker or the automation engine.</summary>
    public bool AutomationAdjacent { get; init; }

    /// <summary>Gets a value indicating whether the decision was taken before the service exists in any declaration.</summary>
    public bool Proposal { get; init; }

    /// <summary>Gets a value indicating whether the service does sustained CPU work with no hardware path on the storage host.</summary>
    public bool CpuHeavy { get; init; }

    /// <summary>Gets a value indicating whether the service is light and used daily by the household.</summary>
    public bool HouseholdFacing { get; init; }
}
