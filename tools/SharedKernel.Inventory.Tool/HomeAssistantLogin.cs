namespace SharedKernel.Inventory.Tool;

/// <summary>A declared Home Assistant account that a command signs in with.</summary>
/// <param name="Username">The local login.</param>
/// <param name="Name">The display name that <c>auth/current_user</c> reports, which the signed-in account must carry.</param>
/// <param name="PasswordRef">The environment variable that holds the password, never the password itself.</param>
internal sealed record HomeAssistantLogin(string Username, string Name, string PasswordRef);
