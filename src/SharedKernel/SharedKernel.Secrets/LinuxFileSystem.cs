using System.Runtime.InteropServices;

namespace SharedKernel.Secrets;

/// <summary>
/// Makes a rename durable through glibc. Where the library or the file system does not support flushing a directory, the
/// call does nothing.
/// </summary>
internal static class LinuxFileSystem
{
    /// <summary>
    /// Flushes <paramref name="directory"/> to disk, so that a rename in it survives a crash. A file system that cannot
    /// flush a directory is skipped, as is a platform without glibc.
    /// </summary>
    /// <exception cref="IOException">The directory could not be opened or flushed.</exception>
    public static void FlushDirectory(string directory)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        try
        {
            Flush(directory);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // Without glibc there is no way to flush a directory; the rename stands as the file system keeps it.
        }
    }

    private static void Flush(string directory)
    {
        using var descriptor = Libc.open(directory, Libc.O_RDONLY);
        var error = Marshal.GetLastPInvokeError();
        if (descriptor.IsInvalid)
        {
            throw new IOException($"The directory could not be opened to flush it to disk: {Marshal.GetPInvokeErrorMessage(error)}");
        }

        if (Libc.fsync(descriptor) != 0)
        {
            error = Marshal.GetLastPInvokeError();
            if (error != Libc.EINVAL)
            {
                throw new IOException($"The directory could not be flushed to disk: {Marshal.GetPInvokeErrorMessage(error)}");
            }
        }
    }
}
