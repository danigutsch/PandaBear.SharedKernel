namespace SharedKernel.InfrastructureInventory;

/// <summary>A requested role and its consumer-defined hardware requirements.</summary>
/// <param name="Id">Identifier unique among the inventory roles.</param>
/// <param name="RequiredHardwareFacts">Names of hardware facts needed by this role.</param>
public sealed record InventoryRole(string Id, IReadOnlyList<string> RequiredHardwareFacts);
