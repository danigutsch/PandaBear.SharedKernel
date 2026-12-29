namespace SharedKernel.Backups.Restic;

/// <summary>How often restic reported one kind of error.</summary>
/// <param name="Message">The message without the path.</param>
/// <param name="Count">How often it occurred.</param>
internal sealed record BackupReportKind(string Message, int Count);
