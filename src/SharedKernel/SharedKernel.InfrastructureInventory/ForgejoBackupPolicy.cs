namespace SharedKernel.InfrastructureInventory;

/// <summary>Defines archive custody and the private Git blob used to verify a recovered Forgejo.</summary>
/// <param name="RecipientGroup">Declared recipients entitled to decrypt the backup.</param>
/// <param name="Repository">Forgejo repository in owner/name form.</param>
/// <param name="Path">Private repository file read through the API.</param>
/// <param name="TokenSecret">Declared SOPS selector for a separate, read-only API token.</param>
public sealed record ForgejoBackupPolicy(string RecipientGroup, string Repository, string Path, string TokenSecret);
