namespace SharedKernel.Inventory.Tool;

/// <summary>The outcome of comparing one declared item with the server.</summary>
/// <param name="Item">The declared item.</param>
/// <param name="Action">What converging it needs.</param>
/// <param name="Live">The existing item, or <see langword="null"/> when there is none.</param>
/// <param name="Attributes">The names of the attributes that differ. Never a value.</param>
internal sealed record VaultwardenChange(VaultwardenItem Item, VaultwardenAction Action, VaultwardenCipher? Live, IReadOnlyList<string> Attributes);
