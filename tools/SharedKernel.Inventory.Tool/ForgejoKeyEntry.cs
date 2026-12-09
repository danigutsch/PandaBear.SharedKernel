namespace SharedKernel.Inventory.Tool;

/// <summary>One key of one account.</summary>
/// <param name="Login">The account name.</param>
/// <param name="Key">The public key line.</param>
internal sealed record ForgejoKeyEntry(string Login, string Key);
