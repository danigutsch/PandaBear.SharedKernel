using SharedKernel.IO;

namespace SharedKernel.Android;

/// <summary>Directories and files that only the current account may use. Windows keeps the access rules of the parent directory.</summary>
internal static class OwnerOnly
{
    private const UnixFileMode FileOwner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode DirectoryOwner = FileOwner | UnixFileMode.UserExecute;

    /// <summary>Returns the path after no part of it proved to be a symbolic link.</summary>
    /// <exception cref="InvalidOperationException">The path is not absolute, or a part of it is a symbolic link.</exception>
    public static string Resolve(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException("The state directory must be an absolute path.");
        }

        var absolute = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var root = Path.GetPathRoot(absolute)!;
        return RepositoryPath.Parse(Path.GetRelativePath(root, absolute).Replace(Path.DirectorySeparatorChar, '/')).ResolveUnder(root);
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
