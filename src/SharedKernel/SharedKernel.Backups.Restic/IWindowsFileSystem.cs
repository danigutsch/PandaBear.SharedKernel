namespace SharedKernel.Backups.Restic;

/// <summary>The calls to a Windows file system that <see cref="ProtectedFiles"/> judges.</summary>
internal interface IWindowsFileSystem
{
    /// <summary>Reports whether a directory exists.</summary>
    bool DirectoryExists(string path);

    /// <summary>Returns the owner and the access rules of a directory. For a link they are those of the link, which is never followed.</summary>
    AccessList DirectoryAccess(string path);

    /// <summary>Creates a directory that only administrators and the system can change.</summary>
    /// <param name="path">The directory.</param>
    /// <param name="isPrivate">Whether the other accounts cannot read it either.</param>
    void CreateDirectory(string path, bool isPrivate);

    /// <summary>Opens a file that nobody can replace until the stream is disposed, or returns <see langword="null"/> when there is none. A link is not followed.</summary>
    /// <param name="path">The file.</param>
    /// <param name="access">The owner and the access rules of the open file.</param>
    Stream? Open(string path, out AccessList? access);

    /// <summary>Writes a file that only administrators and the system can change, and puts it in place at once.</summary>
    void Write(string path, ReadOnlySpan<byte> content);

    /// <summary>Opens an empty file for reading and writing that only administrators and the system can change.</summary>
    /// <param name="path">The file, which is replaced when it exists.</param>
    /// <param name="reader">The only other account that may read it.</param>
    Stream Create(string path, string reader);

    /// <summary>Removes all but the last <paramref name="keep"/> files by name of a directory whose names match a pattern.</summary>
    void Prune(string directory, string pattern, int keep);

    /// <summary>Reports whether a path is on a fixed local drive, and not on a removable or network one.</summary>
    bool IsOnFixedDrive(string path);
}
