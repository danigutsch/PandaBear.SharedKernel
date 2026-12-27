using SharedKernel.IO;

namespace SharedKernel.Android;

/// <summary>Directories and files that only the current account may use. Windows keeps the access rules of the parent directory.</summary>
internal static class OwnerOnly
{
    private const UnixFileMode FileOwner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode DirectoryOwner = FileOwner | UnixFileMode.UserExecute;

    /// <summary>Returns the path with the links of the directories above it resolved, so that a linked home directory works.</summary>
    /// <exception cref="InvalidOperationException">The path is not absolute, or its last name is a symbolic link.</exception>
    /// <exception cref="IOException">A link cannot be resolved.</exception>
    public static string Resolve(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException("The state directory must be an absolute path.");
        }

        var absolute = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Path.GetDirectoryName(absolute) is not { } parent)
        {
            throw new InvalidOperationException("The root of the file system cannot be used as a directory.");
        }

        var resolved = Path.Join(FilePaths.ResolveLinks(parent), Path.GetFileName(absolute));
        return new FileInfo(resolved).LinkTarget is null
            ? resolved
            : throw new InvalidOperationException("The directory itself must not be a symbolic link.");
    }

    /// <summary>Checks that a directory is missing or has mode 0700.</summary>
    /// <exception cref="InvalidOperationException">It is a file, or other accounts can use it.</exception>
    public static void CheckDirectory(string directory)
    {
        if (File.Exists(directory) || (Directory.Exists(directory) && !OperatingSystem.IsWindows() && File.GetUnixFileMode(directory) != DirectoryOwner))
        {
            throw new InvalidOperationException("The state directory must be a directory with mode 0700.");
        }
    }

    /// <summary>Checks that a file has mode 0600.</summary>
    /// <exception cref="InvalidOperationException">It is not a file, or other accounts can use it.</exception>
    public static void CheckFile(string path, string description)
    {
        if (!File.Exists(path) || (!OperatingSystem.IsWindows() && File.GetUnixFileMode(path) != FileOwner))
        {
            throw new InvalidOperationException($"{description} must be a file with mode 0600.");
        }
    }

    /// <summary>Creates a directory with mode 0700 unless it exists.</summary>
    public static void CreateDirectory(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, DirectoryOwner);
        }
    }

    /// <summary>
    /// Replaces a file of the owner in one step. The content is on the disk before the name changes. On Linux the new name is on the disk too when the call
    /// returns; elsewhere a crash directly afterwards can bring the previous file back.
    /// </summary>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static async Task Replace(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            await AtomicFile.Replace(path, async (stream, token) =>
            {
                await stream.WriteAsync(content, token).ConfigureAwait(false);
                await stream.FlushAsync(token).ConfigureAwait(false);
                RandomAccess.FlushToDisk(((FileStream)stream).SafeFileHandle);
            }, cancellationToken).ConfigureAwait(false);
            return;
        }

        AtomicFile.Replace(path, content.Span, FileOwner);
        if (OperatingSystem.IsLinux())
        {
            using var directory = LinuxHeldDirectory.Open(Path.GetDirectoryName(path)!);
            directory.Flush();
        }
    }

    /// <summary>Opens a file that no other run can open at the same time.</summary>
    /// <exception cref="IOException">Another run holds the file.</exception>
    public static FileStream OpenLock(string path)
    {
        FileStreamOptions options = new() { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = FileOwner;
        }

        return new FileStream(path, options);
    }
}
