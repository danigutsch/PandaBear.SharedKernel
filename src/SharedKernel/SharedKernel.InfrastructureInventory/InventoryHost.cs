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

    /// <summary>Gets the address of the host on a network. A validated host has exactly one on each network that it or its services select.</summary>
    /// <param name="networkId">The identifier of the network.</param>
    /// <returns>The IP address as it is declared.</returns>
    /// <exception cref="InvalidOperationException">The host has no address on the network, or more than one.</exception>
    public string AddressOn(string networkId) => Addresses.Single(address => address.NetworkId == networkId).Value;
}
