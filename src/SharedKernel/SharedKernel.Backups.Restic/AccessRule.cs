namespace SharedKernel.Backups.Restic;

/// <summary>An entry of a Windows access control list.</summary>
/// <param name="Sid">The security identifier, or an empty string for an entry of an unknown kind.</param>
/// <param name="Mask">The access mask.</param>
/// <param name="Allow">Whether the entry allows the access.</param>
/// <param name="IsForContentOnly">Whether the entry applies only to what is created in the directory, and not to the directory.</param>
internal sealed record AccessRule(string Sid, int Mask, bool Allow, bool IsForContentOnly = false);
