using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.IO;

/// <summary>Opens a Linux regular file without following its final path component.</summary>
[SupportedOSPlatform("linux")]
public static class LinuxRegularFile
{
    /// <summary>Returns a read-only handle to the verified file. The caller owns the handle.</summary>
    /// <param name="path">An absolute or relative path. The caller supplies any policy for its parent directories.</param>
    /// <param name="requireOwnerOnly">Requires a single hard link, ownership by the process's effective user and no group or other permissions.</param>
    /// <returns>The held file, which remains readable if another entry replaces its name.</returns>
    /// <exception cref="ArgumentException">The path is empty, null or contains a null character.</exception>
    /// <exception cref="IOException">The file cannot be opened, its type cannot be verified or the requested ownership checks fail.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system or its open flags are unsupported, or its C library has no <c>statx</c>.</exception>
    public static SafeFileHandle OpenRead(string path, bool requireOwnerOnly = false)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("Opening a Linux regular file requires Linux.");
        }

        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A path cannot contain a null character.", nameof(path));
        }

        return LinuxFileEntry.OpenAt(LinuxFileEntry.WorkingDirectory, path, directory: false, requireOwnerOnly);
    }
}
