namespace SharedKernel.Inventory.Tool;

/// <summary>The declared accounts of ordinary users and the policy that every one of them is held to.</summary>
/// <param name="Lockout">The failed sign-ins after which the server disables an account.</param>
/// <param name="DisableUnlisted">Whether an enabled account that is neither listed nor the administrator is disabled (never deleted).</param>
/// <param name="Accounts">The listed accounts, unique without regard to case.</param>
internal sealed record JellyfinRoster(int Lockout, bool DisableUnlisted, IReadOnlyList<JellyfinAccount> Accounts);
