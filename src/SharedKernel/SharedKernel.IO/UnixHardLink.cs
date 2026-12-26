#if !NET11_0_OR_GREATER
using System.ComponentModel;
using System.Runtime.InteropServices;
#endif
using System.Runtime.Versioning;

namespace SharedKernel.IO;

/// <summary>Atomically publishes a second name for a completed file on a Unix filesystem.</summary>
[UnsupportedOSPlatform("windows")]
internal static partial class UnixHardLink
{
    // WHY: EEXIST has this value on Linux and macOS.
    private const int EntryExists = 17;

    /// <summary>Creates the destination, or returns false when the system call reports that an entry has the name (<c>EEXIST</c>).</summary>
    /// <exception cref="IOException">The filesystem refuses the hard link for another reason.</exception>
    public static bool TryCreate(string destination, string source)
    {
        try
        {
            Create(destination, source);
            return true;
        }
        catch (IOException exception) when (ErrorNumber(exception) == EntryExists)
        {
            return false;
        }
    }

    /// <summary>Creates the destination only when it is absent, leaving the source in place.</summary>
    /// <exception cref="IOException">The destination already exists or the filesystem refuses the hard link.</exception>
    public static void Create(string destination, string source)
    {
#if NET11_0_OR_GREATER
        File.CreateHardLink(destination, source);
#else
        if (Link(source, destination) != 0)
        {
            throw new IOException("Could not publish the file using a hard link.", new Win32Exception(Marshal.GetLastPInvokeError()));
        }
#endif
    }

    // WHY: On Unix, .NET keeps the errno of a failed file operation in HResult; the direct call below keeps it in the inner exception.
    private static int ErrorNumber(IOException exception) =>
#if NET11_0_OR_GREATER
        exception.HResult;
#else
        (exception.InnerException as Win32Exception)?.NativeErrorCode ?? 0;
#endif

#if !NET11_0_OR_GREATER
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "link", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Link(string source, string destination);
#endif
}
