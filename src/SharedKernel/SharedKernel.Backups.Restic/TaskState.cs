namespace SharedKernel.Backups.Restic;

/// <summary>How a registered task compares with the declared one.</summary>
internal enum TaskState
{
    /// <summary>There is no task of this name.</summary>
    Missing,

    /// <summary>The task is as declared.</summary>
    Current,

    /// <summary>The task runs a worker of this backup for the same account, but something differs.</summary>
    Managed,

    /// <summary>The task is something else, which is never changed.</summary>
    Unknown,
}
