namespace SharedKernel.Backups.Restic;

/// <summary>The files that <see cref="WindowsBackupTask.Run"/> may install.</summary>
/// <param name="Worker">The approved worker, or <see langword="null"/> when it is installed. It needs a declared digest.</param>
/// <param name="BundledWorker">The worker that comes with the tool, which is used without a declared digest, or <see langword="null"/>.</param>
/// <param name="Restic">The approved restic, or <see langword="null"/> when it is installed.</param>
public sealed record WindowsTaskFiles(string? Worker, string? BundledWorker, string? Restic);
