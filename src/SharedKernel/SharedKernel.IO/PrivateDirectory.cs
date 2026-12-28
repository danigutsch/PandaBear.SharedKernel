using System.Runtime.Versioning;

namespace SharedKernel.IO;

/// <summary>Creates directories that only their owner can use.</summary>
public static class PrivateDirectory
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private const UnixFileMode Access = OwnerOnly
        | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    /// <summary>
    /// Creates a directory with mode <c>0700</c> on Unix. Missing parents are created as <see cref="Directory.CreateDirectory(string)"/>
    /// creates them, with the mode that the umask leaves, so only the named directory is private. A directory that exists already
    /// is verified and never changed: it must be a directory and no symbolic link, give its owner every permission and the group
    /// and others none, and, on Linux and macOS, belong to the current user. On Windows the directory is created without a mode
    /// and nothing is verified; the access control list of the parent governs it.
    /// </summary>
    /// <param name="path">The directory, as an absolute or relative path.</param>
    /// <returns>The directory.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    /// <exception cref="IOException">
    /// The path names a file, or the directory, whether it existed or was just created, is not private. The message names it.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">The directory cannot be created.</exception>
    public static DirectoryInfo Create(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows())
        {
            return Directory.CreateDirectory(full);
        }

        var directory = Directory.CreateDirectory(full, OwnerOnly);
        if (directory.LinkTarget is not null || (File.GetUnixFileMode(full) & Access) != OwnerOnly || !IsOwnedByCurrentUser(full))
        {
            throw new IOException(
                $"The directory {full} is not private. It must be a directory of the current user with mode 0700 and no symbolic link.");
        }

        return directory;
    }

    [UnsupportedOSPlatform("windows")]
    private static bool IsOwnedByCurrentUser(string path)
    {
        try
        {
            return UnixFileStatus.ReadPath(path).IsOwnedByCurrentUser;
        }
        catch (PlatformNotSupportedException)
        {
            // WHY: The owner is readable on Linux and macOS only. Elsewhere the mode alone decides.
            return true;
        }
    }
}
