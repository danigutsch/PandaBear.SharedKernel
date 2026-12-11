namespace SharedKernel.Inventory.Tool;

/// <summary>One declared vault item. It names where its value comes from, never the value.</summary>
/// <param name="Name">The item name, unique within the declaration.</param>
/// <param name="Kind">The item shape.</param>
/// <param name="Secret">The <c>file#key</c> reference of the encrypted value.</param>
/// <param name="Username">The login user name, or <see langword="null"/> when the site does not own it.</param>
/// <param name="Uri">The web address, or <see langword="null"/>.</param>
/// <param name="Notes">The complete note text, or <see langword="null"/> when the site does not own it.</param>
/// <param name="Field">The hidden field that holds a note item's value.</param>
/// <param name="SeedOnly">Whether the value is written only when the item does not exist, so that a person's later edit is never overwritten.</param>
internal sealed record VaultwardenItem(string Name, VaultwardenItemKind Kind, string Secret, string? Username, string? Uri, string? Notes, string? Field, bool SeedOnly);
