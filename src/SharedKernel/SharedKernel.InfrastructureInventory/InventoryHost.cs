namespace SharedKernel.InfrastructureInventory;

/// <summary>A host and its declared memberships, addresses, and hardware facts.</summary>
/// <param name="Id">Identifier unique among the inventory hosts.</param>
/// <param name="RoleIds">Identifiers of roles assigned to the host.</param>
/// <param name="Addresses">IP addresses attached to declared networks.</param>
/// <param name="HardwareFacts">Consumer-defined hardware facts by name.</param>
public sealed record InventoryHost(
    string Id,
    IReadOnlyList<string> RoleIds,
    IReadOnlyList<InventoryAddress> Addresses,
    IReadOnlyDictionary<string, string> HardwareFacts)
{
    /// <summary>Gets the optional management endpoint and deployment directories for an explicitly provisioned Linux host.</summary>
    public HostManagement? Management { get; init; }
}
