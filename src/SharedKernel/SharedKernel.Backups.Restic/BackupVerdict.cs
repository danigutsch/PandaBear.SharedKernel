namespace SharedKernel.Backups.Restic;

/// <summary>What a check found, from the best to the worst.</summary>
public enum BackupVerdict
{
    /// <summary>The backup is current, the restored file is as declared, or the catalog agrees with the backups.</summary>
    Passed = 0,

    /// <summary>The inventory says that the machine makes no backup, with a reason.</summary>
    Dormant = 1,

    /// <summary>The host differs from the declaration, and nothing was changed.</summary>
    Pending = 2,

    /// <summary>The backup is stale or missing, a restored file is missing or differs, or the catalog does not agree with the backups.</summary>
    Failed = 3,

    /// <summary>The check was refused or could not be done.</summary>
    Refused = 4,
}
