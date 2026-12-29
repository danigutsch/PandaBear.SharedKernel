namespace SharedKernel.Workstation;

/// <summary>Where a notification goes, as the protected document has it.</summary>
/// <param name="Address">The HTTPS address, when the declaration has none.</param>
/// <param name="User">The user name, when the declaration has none.</param>
/// <param name="Password">The password of the user.</param>
/// <param name="Token">The bearer token.</param>
internal sealed record NotificationRecipientDocument(string? Address = null, string? User = null, string? Password = null, string? Token = null);
