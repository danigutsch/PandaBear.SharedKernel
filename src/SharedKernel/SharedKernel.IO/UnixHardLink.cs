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
    /// <summary>Creates the destination only when it is absent, leaving the source in place.</summary>
    /// <exception cref="IOException">The destination already exists or the filesystem refuses the hard link.</exception>
    internal static void Create(string destination, string source)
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

#if !NET11_0_OR_GREATER
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "link", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Link(string source, string destination);
#endif
}
