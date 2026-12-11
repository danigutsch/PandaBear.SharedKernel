namespace SharedKernel.Inventory.Tool;

/// <summary>The paths that one invocation names.</summary>
/// <param name="Declaration">The declaration.</param>
/// <param name="Root">The directory that holds the encrypted files, or <see langword="null"/> for the declaration's directory.</param>
/// <param name="Identity">The age identity file, or <see langword="null"/> when no encrypted value is needed.</param>
/// <param name="Inventory">The site inventory whose recipient policy is checked first, or <see langword="null"/>.</param>
internal sealed record VaultwardenRequest(string Declaration, string? Root, string? Identity, string? Inventory);
