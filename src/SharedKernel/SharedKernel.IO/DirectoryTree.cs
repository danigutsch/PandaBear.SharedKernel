using System.Runtime.Versioning;

namespace SharedKernel.IO;

/// <summary>Removes and copies whole directory trees without following the links in them.</summary>
public static class DirectoryTree
{
    private const UnixFileMode OwnerAccess = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private static readonly EnumerationOptions Children = new()
    {
        AttributesToSkip = FileAttributes.None,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// Removes a directory with everything in it, including directories that nobody may read or change and read-only files, without
    /// starting a program. A symbolic link or a junction is removed itself, at any depth and as the path itself; its target is neither
    /// entered, changed nor removed. Every directory in the tree is made readable, writable and searchable for its owner before
    /// its entries are removed. A file at the path is removed as well.
    /// </summary>
    /// <remarks>
    /// Nothing outside the tree is changed, so a tree in a parent that does not allow removal stays and is returned. Entries are
    /// inspected by path: do not use this on a tree that another account can change while the removal runs.
    /// </remarks>
    /// <param name="path">The directory, as an absolute or relative path. A path where nothing exists is accepted.</param>
    /// <returns>The full paths of what is left, deepest first. The list is empty when nothing is left at <paramref name="path"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static IReadOnlyList<string> Remove(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        List<string> left = [];
        RemoveEntry(Directory.Exists(full) ? new DirectoryInfo(full) : new FileInfo(full), left);
        return left;
    }

    /// <summary>
    /// Copies a directory with everything in it to a path where nothing exists yet. File and directory symbolic links are copied
    /// as links with their targets as written, so a relative link stays relative and no link is followed; only a link as
    /// <paramref name="source"/> itself is followed. On Unix every copied file and directory gets the permission bits of its
    /// original. Owners, times, extended attributes and hard links between files are not kept.
    /// </summary>
    /// <remarks>
    /// Missing parents of the destination are created. A failed or cancelled copy leaves what it copied so far; remove it with
    /// <see cref="Remove"/>. On Linux and macOS an entry that is neither a file, a directory nor a symbolic link, such as a socket
    /// or a named pipe, fails the copy.
    /// </remarks>
    /// <param name="source">The directory to copy.</param>
    /// <param name="destination">The path of the copy. Nothing may exist there, not even an empty directory.</param>
    /// <param name="ct">Cancels the copy between two entries.</param>
    /// <exception cref="ArgumentException">
    /// A path is empty, or <paramref name="destination"/> is <paramref name="source"/> or lies in it once the symbolic links in both
    /// paths are resolved, compared without regard to case.
    /// </exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="source"/> is not an existing directory.</exception>
    /// <exception cref="IOException">Something exists at <paramref name="destination"/>, or an entry cannot be copied.</exception>
    /// <exception cref="UnauthorizedAccessException">An entry cannot be read or created.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static void Copy(string source, string destination, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(destination);
        var from = new DirectoryInfo(Path.GetFullPath(source));
        var to = Path.GetFullPath(destination);
        if (!from.Exists)
        {
            throw new DirectoryNotFoundException($"The directory {from.FullName} does not exist, so it cannot be copied.");
        }

        if (IsSameOrInside(to, from.FullName))
        {
            throw new ArgumentException($"The destination {to} is the copied directory {from.FullName} or lies in it.", nameof(destination));
        }

        if (IsPresent(new FileInfo(to)))
        {
            throw new IOException($"The destination {to} exists already. A copy needs a path where nothing exists.");
        }

        CopyDirectory(from, to, ct);
    }

    private static void RemoveEntry(FileSystemInfo entry, List<string> left)
    {
        try
        {
            if (!IsPresent(entry))
            {
                return;
            }

            if (entry is DirectoryInfo directory && !IsLink(directory))
            {
                RemoveChildren(directory, left);
            }

            Delete(entry);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            entry.Refresh();
            if (IsPresent(entry))
            {
                left.Add(entry.FullName);
            }
        }
    }

    private static void RemoveChildren(DirectoryInfo directory, List<string> left)
    {
        if (!OperatingSystem.IsWindows())
        {
            GrantOwnerAccess(directory.FullName);
        }

        foreach (var child in directory.EnumerateFileSystemInfos("*", Children).ToList())
        {
            RemoveEntry(child, left);
        }
    }

    // WHY: The mode is set by path, which follows a link. The caller passes only a directory that it found not to be one.
    [UnsupportedOSPlatform("windows")]
    private static void GrantOwnerAccess(string directory)
    {
        var mode = File.GetUnixFileMode(directory);
        if ((mode & OwnerAccess) != OwnerAccess)
        {
            File.SetUnixFileMode(directory, mode | OwnerAccess);
        }
    }

    private static void Delete(FileSystemInfo entry)
    {
        if (OperatingSystem.IsWindows() && entry.Attributes.HasFlag(FileAttributes.ReadOnly))
        {
            entry.Attributes &= ~FileAttributes.ReadOnly;
        }

        if (entry is DirectoryInfo)
        {
            Directory.Delete(entry.FullName, recursive: false);
        }
        else
        {
            File.Delete(entry.FullName);
        }
    }

    private static bool IsPresent(FileSystemInfo entry) => entry.LinkTarget is not null || entry.Exists || Directory.Exists(entry.FullName);

    private static bool IsLink(FileSystemInfo entry) => entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static bool IsSameOrInside(string path, string directory)
    {
        var resolved = Path.TrimEndingDirectorySeparator(FilePaths.ResolveLinks(path));
        var root = Path.TrimEndingDirectorySeparator(FilePaths.ResolveLinks(directory));
        return resolved.Equals(root, StringComparison.OrdinalIgnoreCase)
            || resolved.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static void CopyDirectory(DirectoryInfo from, string to, CancellationToken ct)
    {
        Directory.CreateDirectory(to);
        foreach (var entry in from.EnumerateFileSystemInfos("*", Children))
        {
            ct.ThrowIfCancellationRequested();
            CopyEntry(entry, Path.Join(to, entry.Name), ct);
        }

        // WHY: The mode comes last, because the original can forbid adding entries.
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(to, File.GetUnixFileMode(from.FullName));
        }
    }

    private static void CopyEntry(FileSystemInfo entry, string path, CancellationToken ct)
    {
        if (entry.LinkTarget is { } target)
        {
            _ = entry is DirectoryInfo ? Directory.CreateSymbolicLink(path, target) : File.CreateSymbolicLink(path, target);
        }
        else if (entry is DirectoryInfo directory)
        {
            CopyDirectory(directory, path, ct);
        }
        else
        {
            CopyFile(entry.FullName, path);
        }
    }

    private static void CopyFile(string from, string to)
    {
        if ((OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) && UnixFileStatus.ReadPath(from).Type != UnixFileType.RegularFile)
        {
            throw new IOException($"{from} is neither a file, a directory nor a symbolic link, so it cannot be copied.");
        }

        File.Copy(from, to, overwrite: false);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(to, File.GetUnixFileMode(from));
        }
    }
}
