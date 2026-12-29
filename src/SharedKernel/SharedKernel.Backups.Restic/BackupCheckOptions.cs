namespace SharedKernel.Backups.Restic;

/// <summary>What the checks of a <see cref="BackupVerifier"/> report, and where they look for credentials.</summary>
public sealed class BackupCheckOptions
{
    /// <summary>
    /// Gets a value indicating whether <see cref="BackupFinding.Details"/> is filled: where the credentials of a repository came from, the paths
    /// of its snapshot, and why a machine is dormant. No detail holds a password, the name of a vault item, or the content of a file.
    /// </summary>
    public bool IncludesDetails { get; init; }

    /// <summary>
    /// Gets a value indicating whether the checks of the fleet use only the credential files of the current machine and never start the vault
    /// program. A machine without a matching file is then refused.
    /// </summary>
    public bool UsesOnlyCredentialFiles { get; init; }
}
