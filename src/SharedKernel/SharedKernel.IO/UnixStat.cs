using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.IO;

/// <summary>Reads the status of a Unix filesystem entry with <c>statx</c> on Linux and the <c>stat</c> calls of macOS.</summary>
[UnsupportedOSPlatform("windows")]
internal static unsafe partial class UnixStat
{
    // WHY: The STATX_ constants of the Linux UAPI for type, mode, link count, owner, group, change time and inode, which every filesystem supplies.
    private const uint LinuxFields = 1 | 2 | 4 | 8 | 0x10 | 0x80 | 0x100;

    /// <summary>Reads the status of a held entry.</summary>
    /// <exception cref="IOException">The status cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system is neither Linux nor macOS, or it is Linux with a C library that has no <c>statx</c>.</exception>
    public static UnixFileStatus Read(SafeFileHandle file)
    {
        if (OperatingSystem.IsLinux())
        {
            return Describe(LinuxFileEntry.ReadStatus(file, LinuxFields), string.Create(CultureInfo.InvariantCulture, $"/proc/self/fd/{file.DangerousGetHandle()}"), followsLink: true);
        }

        RequireMac();
        byte* status = stackalloc byte[MacFileStatus.Size];
        int result = IsArm64 ? MacStat(file, status) : MacStat64(file, status);
        return result == 0 ? MacFileStatus.Describe(new ReadOnlySpan<byte>(status, MacFileStatus.Size)) : throw new IOException("The status of the held filesystem entry could not be read.");
    }

    /// <summary>Reads the status of the entry at a path without following a link in the final component.</summary>
    /// <exception cref="IOException">Nothing exists at the path, or its status cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system is neither Linux nor macOS, or it is Linux with a C library that has no <c>statx</c>.</exception>
    public static UnixFileStatus ReadPath(string path)
    {
        if (OperatingSystem.IsLinux())
        {
            const int doNotFollowOrMount = 0x100 | 0x800;
            const int workingDirectory = LinuxFileEntry.WorkingDirectory;
            LinuxFileStatus linux = default;
            return LinuxFileEntry.WithStatx(() => LinuxStat(workingDirectory, path, doNotFollowOrMount, LinuxFields, out linux)) == 0 && (linux.Mask & LinuxFields) == LinuxFields
                ? Describe(linux, path, followsLink: false)
                : throw PathFailure(path);
        }

        RequireMac();
        byte* status = stackalloc byte[MacFileStatus.Size];
        int result = IsArm64 ? MacLinkStat(path, status) : MacLinkStat64(path, status);
        return result == 0 ? MacFileStatus.Describe(new ReadOnlySpan<byte>(status, MacFileStatus.Size)) : throw PathFailure(path);
    }

    /// <summary>Returns the numeric effective user of the process.</summary>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "geteuid")]
    public static partial uint EffectiveUser();

    // WHY: macOS on arm64 has only the 64-bit inode layout; on x64 the functions with that layout carry a suffix.
    private static bool IsArm64 => RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    private static void RequireMac()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException("The status of a filesystem entry can be read on Linux and macOS only.");
        }
    }

    /// <summary>Returns the time that a structure of the operating system holds.</summary>
    public static DateTimeOffset Time(long seconds, long nanoseconds) =>
        DateTimeOffset.FromUnixTimeSeconds(seconds).AddTicks(nanoseconds / TimeSpan.NanosecondsPerTick);

    [SupportedOSPlatform("linux")]
    private static UnixFileStatus Describe(LinuxFileStatus status, string path, bool followsLink) => new(status.Mode, status.Owner, status.Links, status.Device, status.Inode)
    {
        ChangeTime = Time(status.ChangeSeconds, status.ChangeNanoseconds),
        HasPrivateGroup = ((UnixFileMode)status.Mode).HasFlag(UnixFileMode.GroupWrite) && PrivateGroup.Has(status.Owner, status.Group, path, followsLink),
    };

    private static IOException PathFailure(string path)
    {
        const int noEntry = 2;
        const int notADirectory = 20;
        int error = Marshal.GetLastPInvokeError();
        return error is noEntry or notADirectory
            ? new FileNotFoundException($"Nothing exists at '{path}'.", path)
            : new IOException($"The status of '{path}' could not be read: {Marshal.GetPInvokeErrorMessage(error)}");
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int LinuxStat(int directory, string path, int flags, uint fields, out LinuxFileStatus status);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "fstat")]
    private static partial int MacStat(SafeFileHandle file, byte* status);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "fstat$INODE64")]
    private static partial int MacStat64(SafeFileHandle file, byte* status);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "lstat", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int MacLinkStat(string path, byte* status);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libSystem.B.dylib", EntryPoint = "lstat$INODE64", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int MacLinkStat64(string path, byte* status);
}
