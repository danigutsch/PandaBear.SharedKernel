namespace SharedKernel.Backups.Restic;

/// <summary>
/// Where a restore proof puts the restored files and whether they stay there. By default they go to a new private directory for temporary
/// files, which is always removed.
/// </summary>
public sealed class RestoreOutput
{
    /// <summary>
    /// Gets the absolute path of the directory that gets the files and keeps them, or <see langword="null"/>. It is created, or it is an empty
    /// directory of the account with mode 0700, and it is outside the home directory and the repository.
    /// </summary>
    public string? Target { get; init; }

    /// <summary>Gets a value indicating whether the directory for temporary files is kept. It cannot be combined with <see cref="Target"/>.</summary>
    public bool KeepsTemporaryFiles { get; init; }

    /// <summary>
    /// Gets what is called with the path of a directory that is kept, before the restore starts, so that the path is known after a failure or a
    /// cancellation too.
    /// </summary>
    public Func<string, Task>? OnKept { get; init; }
}
