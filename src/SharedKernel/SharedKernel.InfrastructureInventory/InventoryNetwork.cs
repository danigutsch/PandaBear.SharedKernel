namespace SharedKernel.InfrastructureInventory;

/// <summary>A logical network and its address namespace.</summary>
/// <param name="Id">Identifier unique among the inventory networks.</param>
public sealed record InventoryNetwork(string Id);
