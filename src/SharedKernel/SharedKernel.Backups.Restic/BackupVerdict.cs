namespace SharedKernel.Backups.Restic;

/// <summary>What a check found, from the best to the worst.</summary>
public enum BackupVerdict
{
    /// <summary>The backup is current, or the restored file is as declared.</summary>
    Passed = 0,

    /// <summary>The inventory says that the machine makes no backup, with a reason.</summary>
    Dormant = 1,

    /// <summary>The host differs from the declaration, and nothing was changed.</summary>
    Pending = 2,

    /// <summary>The backup is stale or missing, or a restored file is missing or differs.</summary>
    Failed = 3,

    /// <summary>The check was refused or could not be done.</summary>
    Refused = 4,
}
