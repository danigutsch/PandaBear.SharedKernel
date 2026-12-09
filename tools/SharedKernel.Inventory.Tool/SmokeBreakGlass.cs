namespace SharedKernel.Inventory.Tool;

/// <summary>The local account whose credential the check exercises.</summary>
/// <param name="User">The account name.</param>
/// <param name="PasswordReference">The name of the environment variable that holds the password; the declaration never holds it.</param>
internal sealed record SmokeBreakGlass(string User, string PasswordReference);
