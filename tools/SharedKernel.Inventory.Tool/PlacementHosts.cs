namespace SharedKernel.Inventory.Tool;

/// <summary>The names of the three hosts that the gates answer with, as the site calls them.</summary>
/// <param name="Storage">The host that holds the pool and boots unattended: pins, replication and recoverability land here.</param>
/// <param name="General">The default host: whatever nothing decides lands here.</param>
/// <param name="Appliance">The host that runs add-ons and nothing else.</param>
internal sealed record PlacementHosts(string Storage, string General, string Appliance)
{
    /// <summary>Gets the names in ordinal order, as the refusal of a pending move lists them.</summary>
    internal IReadOnlyList<string> Names => [.. new[] { Storage, General, Appliance }.Order(StringComparer.Ordinal)];

    /// <summary>Returns whether a name is one of the three hosts.</summary>
    /// <param name="name">The name.</param>
    internal bool Contains(string name) => name == Storage || name == General || name == Appliance;
}
