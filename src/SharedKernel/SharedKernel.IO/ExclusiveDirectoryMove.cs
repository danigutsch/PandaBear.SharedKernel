using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SharedKernel.IO;

/// <summary>Renames a directory on one filesystem without replacing any concurrent destination, including an empty directory.</summary>
internal static partial class ExclusiveDirectoryMove
{
    /// <summary>Moves the completed tree, or returns false if another entry already occupies its destination.</summary>
    /// <exception cref="IOException">The filesystem refused the exclusive rename.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system has no supported exclusive rename implementation.</exception>
    public static bool TryMove(string source, string destination)
    {
        var tree = new DirectoryInfo(source);
        if (!tree.Exists || tree.LinkTarget is not null)
        {
            throw new IOException("The completed generation must be a directory.");
        }

        bool moved;
        if (OperatingSystem.IsWindows())
        {
            moved = MoveWindows(source, destination, 0);
        }
        else if (OperatingSystem.IsMacOS())
        {
            moved = RenameMac(source, destination, 4) == 0; // WHY: 4 is RENAME_EXCL.
        }
        else if (OperatingSystem.IsLinux())
        {
            moved = RenameLinux(-100, source, -100, destination, 1) == 0; // WHY: -100 is AT_FDCWD and 1 is RENAME_NOREPLACE.
        }
        else
        {
            throw new PlatformNotSupportedException("Atomic exclusive directory publication requires Windows, Linux or macOS.");
        }

        if (moved)
        {
            return true;
        }

        var error = Marshal.GetLastPInvokeError();
        if (Path.Exists(destination))
        {
            return false;
        }

        throw new IOException("The filesystem refused exclusive directory publication.", new Win32Exception(error));
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "renameat2", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int RenameLinux(int oldDirectory, string source, int newDirectory, string destination, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "renamex_np", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int RenameMac(string source, string destination, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveWindows(string source, string destination, uint flags);
}
