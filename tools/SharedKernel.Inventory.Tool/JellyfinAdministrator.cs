namespace SharedKernel.Inventory.Tool;

/// <summary>The break-glass administrator that the startup wizard creates and that every later request signs in as.</summary>
/// <param name="Name">The administrator's user name.</param>
/// <param name="PasswordRef">The environment variable that holds the declared password.</param>
/// <param name="PreviousPasswordRef">The environment variable that holds the password of the previous generation during a rotation, or <see langword="null"/> when none is declared.</param>
internal sealed record JellyfinAdministrator(string Name, string PasswordRef, string? PreviousPasswordRef);
