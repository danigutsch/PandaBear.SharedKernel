namespace SharedKernel.InfrastructureInventory;

/// <summary>An IP address on a declared network.</summary>
/// <param name="NetworkId">Identifier of the network that owns the address.</param>
/// <param name="Value">IPv4 or IPv6 address text without an interface scope.</param>
public sealed record InventoryAddress(string NetworkId, string Value);
