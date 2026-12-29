namespace SharedKernel.Backups.Restic;

/// <summary>What one check looks at.</summary>
/// <param name="Name">The name in the report.</param>
/// <param name="Credentials">The credentials of the repository.</param>
/// <param name="Root">The directory that a snapshot must hold, in the spelling of the snapshot tree, or <see langword="null"/> for any.</param>
/// <param name="MaxAgeDays">The largest age in days.</param>
/// <param name="CredentialSource">Where the credentials came from, as a report names it.</param>
internal sealed record BackupTarget(string Name, RepositoryCredentials Credentials, string? Root, int MaxAgeDays, string CredentialSource);
