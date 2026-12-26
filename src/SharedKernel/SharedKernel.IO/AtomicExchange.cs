using System.Runtime.InteropServices;

namespace SharedKernel.IO;

/// <summary>Swaps what two paths name in one step.</summary>
public static partial class AtomicExchange
{
    private const int InvalidArgument = 22;
    private const int NotImplementedByKernel = 38;
    private const int NotSupported = 95;

    /// <summary>
    /// Swaps the entries at <paramref name="first"/> and <paramref name="second"/> atomically: no other process can observe a
    /// moment in which one of the names is missing, or change either name in between. Afterwards each name holds the entry of
    /// the other, so a replacement can check what it displaced and exchange it back.
    /// </summary>
    /// <remarks>
    /// The exchange exists on Linux with glibc 2.28 or later (<c>renameat2</c> with <c>RENAME_EXCHANGE</c>) and a filesystem
    /// that supports it. macOS, Windows, a system without glibc and other filesystems get <see langword="false"/> and an
    /// unchanged filesystem, so the caller takes its own path there. The entries can be files, directories or symbolic links,
    /// also of different types; a link in the final component is moved itself, never followed. Nothing is flushed to disk.
    /// </remarks>
    /// <param name="first">An existing entry.</param>
    /// <param name="second">An existing entry on the same filesystem.</param>
    /// <returns><see langword="true"/> when the names were swapped, or <see langword="false"/> when the platform or the filesystem cannot swap names, or one entry is a directory that contains the other.</returns>
    /// <exception cref="ArgumentException">A path is <see langword="null"/>, empty or contains a null character.</exception>
    /// <exception cref="IOException">The exchange failed for another reason, such as a missing entry, denied access or two filesystems. Nothing changed.</exception>
    public static bool TryExchange(string first, string second)
    {
        RequireName(first, nameof(first));
        RequireName(second, nameof(second));
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        const uint exchange = 2;
        int result;
        int error;
        try
        {
            result = Rename(LinuxFileEntry.WorkingDirectory, first, LinuxFileEntry.WorkingDirectory, second, exchange);
            error = Marshal.GetLastPInvokeError();
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }

        return result == 0 || (error is InvalidArgument or NotImplementedByKernel or NotSupported
            ? false
            : throw new IOException($"The two names could not be exchanged: {Marshal.GetPInvokeErrorMessage(error)}"));
    }

    private static void RequireName(string path, string parameter)
    {
        ArgumentException.ThrowIfNullOrEmpty(path, parameter);
        if (path.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A path cannot contain a null character.", parameter);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc.so.6", EntryPoint = "renameat2", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Rename(int firstDirectory, string first, int secondDirectory, string second, uint flags);
}
