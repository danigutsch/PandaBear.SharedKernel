namespace SharedKernel.Backups.Restic;

/// <summary>The files of the scheduled backup, with the checks of their access rules.</summary>
internal interface IWindowsFiles
{
    /// <summary>Reports whether a file is installed with its digest.</summary>
    /// <exception cref="InvalidOperationException">Another account than the administrators and the system can change the file or its directory.</exception>
    Task<bool> IsInstalled(ApprovedFile file, CancellationToken cancellationToken);

    /// <summary>Writes a file to its directory so that only administrators and the system can change it.</summary>
    /// <exception cref="InvalidOperationException">Another account can change the directory.</exception>
    void Publish(ApprovedFile file, ReadOnlySpan<byte> content);

    /// <summary>Opens an installed file after the checks of <see cref="IsInstalled"/>. Until the stream is disposed, nobody can replace the file.</summary>
    /// <exception cref="InvalidOperationException">The file is missing, has another digest, or can be changed by another account.</exception>
    Task<Stream> Hold(ApprovedFile file, CancellationToken cancellationToken);

    /// <summary>Checks that only administrators and the system can change a file or replace it through a directory above it.</summary>
    /// <exception cref="InvalidOperationException">The file is missing, a part of its path is a link, or another account can change it.</exception>
    void RequireProtected(string path);

    /// <summary>Creates a directory in the protected directory when it is missing, and checks that only administrators and the system have access to it.</summary>
    /// <exception cref="InvalidOperationException">A part of the path is a link, or another account has access to the directory.</exception>
    void PreparePrivateDirectory(string path);

    /// <summary>Opens a file that belongs to the current account and that no other account may read.</summary>
    /// <exception cref="InvalidOperationException">Another account has access to the file.</exception>
    Stream OpenPrivate(string path);

    /// <summary>Opens an empty report file that only the administrators, the system, and the account of the task can read.</summary>
    /// <exception cref="InvalidOperationException">Another account can change the directory.</exception>
    Stream CreateReport(string path);

    /// <summary>Removes all but the newest files of a directory whose names match a pattern. The names sort by their age.</summary>
    void Prune(string directory, string pattern, int keep);

    /// <summary>Reports whether a path is on a fixed local drive, of which Windows can make a snapshot.</summary>
    bool IsOnFixedDrive(string path);
}
