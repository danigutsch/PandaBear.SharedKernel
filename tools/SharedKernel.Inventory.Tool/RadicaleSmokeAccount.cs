namespace SharedKernel.Inventory.Tool;

/// <summary>One calendar account whose login the smoke check exercises.</summary>
/// <param name="User">The account name.</param>
/// <param name="PasswordReference">The name of the environment variable that holds the password; the declaration never holds it.</param>
internal sealed record RadicaleSmokeAccount(string User, string PasswordReference);
