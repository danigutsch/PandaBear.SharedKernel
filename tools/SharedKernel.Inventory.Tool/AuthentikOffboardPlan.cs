namespace SharedKernel.Inventory.Tool;

/// <summary>What belongs to one named person in Authentik, read before anything is changed.</summary>
/// <param name="Username">The named person.</param>
/// <param name="Account">The live account, or <see langword="null"/> when there is none.</param>
/// <param name="Declared">Whether the declaration still declares the person.</param>
/// <param name="OwnsToken">Whether the account is the owner of the API token in use.</param>
internal sealed record AuthentikOffboardPlan(string Username, AuthentikAccount? Account, bool Declared, bool OwnsToken);
