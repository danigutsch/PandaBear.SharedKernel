using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.Backups.Restic;

/// <summary>Opens files and directories without following a link in the last part of the path, which no managed call can do.</summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsHandle
{
    private const uint GenericRead = 0x80000000;
    private const uint ReadControl = 0x00020000;
    private const uint ReadAttributes = 0x00000080;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;

    /// <summary>Opens a directory to read its attributes and its access rules.</summary>
    /// <exception cref="IOException">The directory cannot be opened.</exception>
    public static SafeFileHandle OpenDirectory(string path) =>
        Open(path, ReadControl | ReadAttributes, FileShare.ReadWrite | FileShare.Delete, BackupSemantics);

    /// <summary>Opens a file that nobody can write or replace until the handle is closed.</summary>
    /// <exception cref="IOException">The file cannot be opened.</exception>
    public static SafeFileHandle OpenFile(string path) => Open(path, GenericRead, FileShare.Read, 0);

    private static SafeFileHandle Open(string path, uint access, FileShare share, uint flags)
    {
        var handle = CreateFile(path, access, share, 0, OpenExisting, flags | OpenReparsePoint, 0);
        if (!handle.IsInvalid)
        {
            return handle;
        }

        var error = Marshal.GetLastPInvokeError();
        handle.Dispose();
        throw new IOException($"{path} cannot be opened.", new Win32Exception(error));
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, FileShare share, nint security, uint disposition, uint flags, nint template);
}
