using System.Runtime.Versioning;

namespace SharedKernel.IO;

/// <summary>Reads who owns a Linux directory without following its final path component.</summary>
[SupportedOSPlatform("linux")]
public static class LinuxDirectory
{
    /// <summary>Returns whether a directory belongs to the process's effective user. It changes nothing, and root owns only its own directories. The user needs no permission to read the directory.</summary>
    /// <param name="path">An absolute or relative path. The caller supplies any policy for its mode and its parent directories.</param>
    /// <returns><see langword="true"/> when the effective user owns the directory.</returns>
    /// <exception cref="ArgumentException">The path is empty, null or contains a null character.</exception>
    /// <exception cref="IOException">The path names no directory, it cannot be reached, or its owner cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system or its open flags are unsupported, or its C library has no <c>statx</c>.</exception>
    public static bool IsOwnedByCurrentUser(string path)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("Reading the owner of a Linux directory requires Linux.");
        }

        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A path cannot contain a null character.", nameof(path));
        }

        return IsOwnedBy(path, LinuxFileEntry.EffectiveUser());
    }

    /// <summary>Returns whether a directory belongs to a user.</summary>
    /// <exception cref="IOException">The path names no directory, it cannot be opened, or its owner cannot be read.</exception>
    internal static bool IsOwnedBy(string path, uint user)
    {
        using var directory = LinuxFileEntry.OpenAt(LinuxFileEntry.WorkingDirectory, path, directory: true, pathOnly: true);
        return LinuxFileEntry.ReadStatus(directory, LinuxFileEntry.Owner).Owner == user;
    }
}
