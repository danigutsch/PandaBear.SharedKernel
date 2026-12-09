namespace SharedKernel.Inventory.Tool;

/// <summary>One declared person who has an account on the server.</summary>
/// <param name="Name">The user name.</param>
/// <param name="PasswordRef">The environment variable that holds the password of this account.</param>
internal sealed record JellyfinAccount(string Name, string PasswordRef);
