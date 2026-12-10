namespace SharedKernel.Inventory.Tool;

/// <summary>Where the values of every credential name with a given prefix are kept.</summary>
/// <param name="Secret">The encrypted key, with <c>{name}</c> where the rest of the credential name goes.</param>
/// <param name="Revision">The revision whose copy of the file is read instead of the working tree, or <see langword="null"/>.</param>
/// <param name="Optional">Whether a source that holds no value is skipped instead of refused.</param>
internal sealed record CredentialPattern(string Secret, string? Revision, bool Optional);
