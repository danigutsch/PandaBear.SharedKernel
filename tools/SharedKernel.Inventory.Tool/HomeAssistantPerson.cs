namespace SharedKernel.Inventory.Tool;

/// <summary>A person who is declared to hold a personal Home Assistant administrator account.</summary>
/// <param name="Username">Normalized login of the account.</param>
/// <param name="Name">Display name given to the account when it is created.</param>
/// <param name="PasswordRef">Name of the site-supplied environment variable that holds the initial password.</param>
internal sealed record HomeAssistantPerson(string Username, string Name, string PasswordRef);
