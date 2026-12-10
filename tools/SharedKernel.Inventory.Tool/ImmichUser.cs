namespace SharedKernel.Inventory.Tool;

/// <summary>One account of an Immich instance, as the administrator lists them.</summary>
/// <param name="Id">The account identifier.</param>
/// <param name="Email">The account address.</param>
/// <param name="IsAdmin">Whether the account holds the administrator role.</param>
internal sealed record ImmichUser(string Id, string Email, bool IsAdmin);
