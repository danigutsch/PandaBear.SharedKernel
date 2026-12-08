namespace SharedKernel.InfrastructureInventory;

/// <summary>Names an encrypted file and the group permitted to decrypt it.</summary>
/// <param name="Path">A repository-relative SOPS file path.</param>
/// <param name="RecipientGroup">The identifier of the declared recipient group.</param>
public sealed record InventorySecret(string Path, string RecipientGroup);
