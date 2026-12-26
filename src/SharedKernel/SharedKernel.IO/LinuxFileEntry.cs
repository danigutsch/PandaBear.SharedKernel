using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.IO;

/// <summary>
/// Opens entries relative to an existing Linux directory and checks metadata on the retained descriptor. This source file and
/// <see cref="LinuxFileStatus"/> are linked into SharedKernel.Secrets.
/// </summary>
[SupportedOSPlatform("linux")]
internal static partial class LinuxFileEntry
{
    /// <summary>Requests the Linux statx file-type bits.</summary>
    public const uint Type = 1;
    /// <summary>Requests the Linux statx inode number.</summary>
    public const uint Inode = 0x100;
    /// <summary>Requests the Linux statx numeric owner.</summary>
    public const uint Owner = 8;
    /// <summary>Stands for the working directory in place of a retained directory descriptor.</summary>
    public const int WorkingDirectory = -100;
    private const int PathOnly = 0x200000;
    private const uint ModeLinksOwner = 2 | 4 | Owner;

    /// <summary>
    /// Opens an entry relative to a retained directory and verifies its requested type and ownership. With
    /// <paramref name="pathOnly"/> the descriptor serves only to read metadata and needs no permission on the entry.
    /// </summary>
    /// <exception cref="IOException">The entry cannot be opened or fails its requested attribute checks.</exception>
    public static SafeFileHandle OpenAt(int directoryDescriptor, string path, bool directory, bool requireOwnerOnly = false, bool requireInode = false, bool pathOnly = false)
    {
        // WHY: Linux UAPI asm/fcntl.h overrides O_DIRECTORY and O_NOFOLLOW on ARM and PowerPC.
        var flags = OpenFlags(RuntimeInformation.ProcessArchitecture, directory) | (pathOnly ? PathOnly : 0);
        var handle = Open(directoryDescriptor, path, flags);
        try
        {
            if (handle.IsInvalid)
            {
                throw new IOException("The filesystem entry could not be opened.");
            }

            if (!directory)
            {
                var fields = Type | (requireOwnerOnly ? ModeLinksOwner : 0U) | (requireInode ? Inode : 0U);
                var status = ReadStatus(handle, fields);
                if ((status.Mode & 0xF000) != 0x8000 || requireOwnerOnly
                    && (status.Links != 1 || status.Owner != EffectiveUser() || (status.Mode & 0x3F) != 0))
                {
                    throw new IOException("The file does not meet the requested regular-file or ownership requirements.");
                }
            }

            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>Returns the Linux UAPI flags for opening a retained directory or a regular file.</summary>
    /// <exception cref="PlatformNotSupportedException">The architecture has no supported Linux flag mapping.</exception>
    public static int OpenFlags(Architecture architecture, bool directory)
    {
        var (noFollow, directoryOnly) = architecture switch
        {
            Architecture.Arm or Architecture.Arm64 or Architecture.Armv6 or Architecture.Ppc64le => (0x8000, 0x4000),
            Architecture.X64 or Architecture.X86 or Architecture.S390x or Architecture.LoongArch64 or Architecture.RiscV64 => (0x20000, 0x10000),
            _ => throw new PlatformNotSupportedException("The Linux open flags for this architecture are unknown."),
        };
        const int closeOnExec = 0x80000;
        const int nonBlockingNoControllingTerminal = 0x800 | 0x100;
        return closeOnExec | noFollow | (directory ? directoryOnly : nonBlockingNoControllingTerminal);
    }

    /// <summary>Reads the requested inode metadata through the open descriptor and verifies all requested fields are available.</summary>
    /// <exception cref="IOException">The filesystem did not return every requested field.</exception>
    /// <exception cref="PlatformNotSupportedException">The C library has no <c>statx</c>.</exception>
    public static LinuxFileStatus ReadStatus(SafeFileHandle file, uint fields)
    {
        const int emptyPath = 0x1000;
        LinuxFileStatus status = default;
        if (WithStatx(() => Statx(file, "", emptyPath, fields, out status)) != 0 || (status.Mask & fields) != fields)
        {
            throw new IOException("The requested metadata of the held filesystem entry could not be read.");
        }

        return status;
    }

    /// <summary>Runs a call of <c>statx</c> and reports a C library that lacks it as an unsupported platform.</summary>
    /// <exception cref="PlatformNotSupportedException">The C library has no <c>statx</c>.</exception>
    public static int WithStatx(Func<int> call)
    {
        try
        {
            return call();
        }
        catch (EntryPointNotFoundException exception)
        {
            throw new PlatformNotSupportedException("The C library of this system has no statx, which reading the status of a file needs.", exception);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "openat", StringMarshalling = StringMarshalling.Utf8)]
    private static partial SafeFileHandle Open(int parent, string path, int flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Statx(SafeFileHandle file, string path, int flags, uint fields, out LinuxFileStatus status);

    /// <summary>Returns the numeric effective user of the process.</summary>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "geteuid")]
    public static partial uint EffectiveUser();
}
