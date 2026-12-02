using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.Secrets;

/// <summary>Opens nonlinked entries and performs same-volume, exclusive renames on supported operating systems.</summary>
internal static unsafe partial class MoveNative
{
    /// <summary>Opens a nonlinked Unix directory or regular file relative to an open parent.</summary>
    /// <exception cref="IOException">The entry cannot be opened with the required type.</exception>
    internal static SafeFileHandle OpenUnix(int parent, string name, bool directory)
    {
        const int linuxNoFollowCloseOnExec = 0x20000 | 0x80000;
        const int macNoFollowCloseOnExec = 0x100 | 0x01000000;
        const int linuxDirectory = 0x10000;
        const int macDirectory = 0x00100000;
        const int linuxNonBlockingNoControllingTerminal = 0x800 | 0x100;
        const int macNonBlockingNoControllingTerminal = 4 | 0x20000;
        int flags = OperatingSystem.IsMacOS()
            ? macNoFollowCloseOnExec | (directory ? macDirectory : macNonBlockingNoControllingTerminal)
            : linuxNoFollowCloseOnExec | (directory ? linuxDirectory : linuxNonBlockingNoControllingTerminal);
        var handle = OpenAt(parent, name, flags);
        try
        {
            if (handle.IsInvalid || (!directory && !IsRegular(handle)))
            {
                throw new IOException("The repository directory or encrypted file could not be opened without following links.");
            }

            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static bool IsRegular(SafeFileHandle file)
    {
        var status = Status(file);
        return (status.Mode & 0xF000) == 0x8000; // S_IFREG
    }

    /// <summary>Identifies the actual held directory without reopening its pathname.</summary>
    internal static (ulong Device, ulong Inode) Identity(SafeFileHandle file)
    {
        var status = Status(file);
        return (status.Device, status.Inode);
    }

    private static (ushort Mode, ulong Device, ulong Inode) Status(SafeFileHandle file)
    {
        // statx is 256 bytes. Darwin's 64-bit struct stat also fits in this buffer.
        byte* info = stackalloc byte[256];
        if (OperatingSystem.IsLinux())
        {
            // AT_EMPTY_PATH asks about this descriptor. Request STATX_TYPE | STATX_INO.
            if (Statx(file, "", 0x1000, 0x101, info) != 0 || (*(uint*)info & 0x101) != 0x101)
            {
                throw new IOException("The identity of a held repository entry could not be read.");
            }

            ulong device = ((ulong)*(uint*)(info + 136) << 32) | *(uint*)(info + 140);
            return (*(ushort*)(info + 28), device, *(ulong*)(info + 32));
        }

        // Darwin arm64 uses the 64-bit inode layout; x64 exports that ABI with a suffix.
        int result = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? MacStat(file, info) : MacStat64(file, info);
        return result == 0
            ? (*(ushort*)(info + 4), *(uint*)info, *(ulong*)(info + 8))
            : throw new IOException("The identity of a held repository entry could not be read.");
    }

    /// <summary>Holds the named Windows directory or file and rejects reparse points.</summary>
    /// <exception cref="IOException">The entry cannot be opened with the required type.</exception>
    internal static SafeFileHandle OpenWindows(string path, bool directory)
    {
        // MS-FSA 2.1.5.1.2.2 counts list-directory access when enforcing the retained handle's sharing mode.
        const uint listDirectory = 0x01;
        const uint readAttributes = 0x80;
        const uint genericRead = 0x80000000;
        const uint openExisting = 3;
        const uint openReparsePoint = 0x00200000;
        const uint backupSemantics = 0x02000000;
        var sharing = directory ? FileShare.ReadWrite : FileShare.Read;
        var handle = CreateFile(path, directory ? listDirectory | readAttributes : genericRead, (uint)sharing, 0,
            openExisting, openReparsePoint | (directory ? backupSemantics : 0), 0);
        uint* info = stackalloc uint[2]; // FILE_ATTRIBUTE_TAG_INFO holds attributes, then a reparse tag.
        if (!handle.IsInvalid && GetFileAttributes(handle, 9, info, 8)
            && ((FileAttributes)info[0] & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) == (directory ? FileAttributes.Directory : 0))
        {
            return handle;
        }

        handle.Dispose();
        throw new IOException("The repository directory or encrypted file could not be opened without following links.");
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "openat", StringMarshalling = StringMarshalling.Utf8)]
    private static partial SafeFileHandle OpenAt(int directory, string path, int flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "renameatx_np", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RenameMac(int oldDirectory, string oldPath, int newDirectory, string newPath, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool MoveWindows(string oldPath, string newPath, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileAttributes(SafeFileHandle file, int informationClass, uint* attributes, uint size);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Statx(SafeFileHandle fd, string path, int flags, uint mask, byte* status);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "fstat")]
    private static partial int MacStat(SafeFileHandle fd, byte* status);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "fstat$INODE64")]
    private static partial int MacStat64(SafeFileHandle fd, byte* status);
}
