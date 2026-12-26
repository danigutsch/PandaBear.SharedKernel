namespace SharedKernel.Backups.Restic;

/// <summary>Reads and writes one task of Task Scheduler.</summary>
internal interface ITaskStore
{
    /// <summary>Returns the task, or <see langword="null"/> when there is none of its name.</summary>
    Task<RegisteredTask?> Read(CancellationToken cancellationToken);

    /// <summary>Creates or updates the task with the access rules of <see cref="AccessList.IsTrustedTask"/>.</summary>
    /// <param name="xml">The definition.</param>
    /// <param name="update">Whether the task exists. Creating one that exists fails.</param>
    /// <param name="cancellationToken">Cancels the registration.</param>
    Task Register(string xml, bool update, CancellationToken cancellationToken);
}
