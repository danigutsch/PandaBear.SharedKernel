namespace SharedKernel.Backups.Restic;

/// <summary>A task as Task Scheduler has it.</summary>
/// <param name="Xml">The definition.</param>
/// <param name="HasKnownOwner">Whether an administrator, the system, or the account of the backup owns the task.</param>
/// <param name="IsProtected">Whether the access rules are those of <see cref="AccessList.IsTrustedTask"/>.</param>
internal sealed record RegisteredTask(string Xml, bool HasKnownOwner, bool IsProtected);
