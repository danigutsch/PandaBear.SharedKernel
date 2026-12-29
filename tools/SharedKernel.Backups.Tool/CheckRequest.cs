using SharedKernel.Backups.Restic;

namespace SharedKernel.Backups.Tool;

/// <summary>Which check a command line asks for.</summary>
/// <param name="IsFleet">Whether the check is about the fleet and not about the sources of this machine.</param>
/// <param name="Name">The source or the machine whose files are restored, or <see langword="null"/> to check only ages.</param>
/// <param name="Snapshot">The full ID of the snapshot to restore, or <see langword="null"/> for the latest.</param>
/// <param name="Target">The directory that gets the restored files and keeps them, or <see langword="null"/>.</param>
/// <param name="KeepsFiles">Whether the temporary directory with the restored files stays.</param>
/// <param name="Options">What the check reports, and where it looks for credentials.</param>
internal sealed record CheckRequest(
    bool IsFleet, string? Name = null, string? Snapshot = null, string? Target = null, bool KeepsFiles = false, BackupCheckOptions? Options = null);
