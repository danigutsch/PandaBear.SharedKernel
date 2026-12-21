using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.Secrets;

internal static unsafe partial class MoveNative
{
    /// <summary>Exclusively creates a private staged file inside the held Unix directory.</summary>
    /// <exception cref="IOException">The private file could not be created.</exception>
    public static SafeFileHandle CreateTemporary(SafeFileHandle parent, out string name)
    {
        int fd;
        if (OperatingSystem.IsMacOS())
        {
            // WHY: This fixed-signature Darwin API supplies O_EXCL and 0600; no variadic open mode on Apple Silicon.
            Span<byte> template = stackalloc byte[".edit.XXXXXXXXXXXX.tmp\0"u8.Length];
            ".edit.XXXXXXXXXXXX.tmp\0"u8.CopyTo(template);
            fixed (byte* buffer = template)
            {
                fd = MacTemporary(parent, buffer, 4, 0x01000000); // WHY: 0x01000000 is O_CLOEXEC.
            }

            name = Encoding.ASCII.GetString(template[..^1]);
        }
        else
        {
            name = $".{RandomNumberGenerator.GetHexString(32)}.tmp";
            fd = LinuxCreate(parent, name, 1 | 0x40 | 0x80 | 0x80000, 0x180); // WHY: the flags are O_WRONLY|O_CREAT|O_EXCL|O_CLOEXEC and the mode is 0600.
        }

        return fd >= 0 ? new SafeFileHandle(fd, ownsHandle: true) : throw new IOException("A private edit file could not be created.");
    }

    /// <summary>Removes the private staged or displaced entry relative to the retained parent.</summary>
    /// <exception cref="IOException">The remaining entry could not be removed.</exception>
    public static void Remove(SafeFileHandle parent, string name)
    {
        if (UnlinkAt(parent, name, 0) != 0 && Marshal.GetLastPInvokeError() != 2) // WHY: 2 is ENOENT.
        {
            throw new IOException($"A saved edit file could not be removed. Inspect {name} before retrying.");
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "openat", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LinuxCreate(SafeFileHandle directory, string path, int flags, int mode);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "mkostempsat_np")]
    private static partial int MacTemporary(SafeFileHandle directory, byte* template, int suffixLength, int flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "unlinkat", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int UnlinkAt(SafeFileHandle directory, string path, int flags);
}
