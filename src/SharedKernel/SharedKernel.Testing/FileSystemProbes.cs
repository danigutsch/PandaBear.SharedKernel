namespace SharedKernel.Testing;

/// <summary>
/// Detects file-system capabilities so tests can skip when the host lacks them, for xUnit <c>SkipUnless</c> conditions. Each
/// condition has a skip reason beside it. A probe that cannot run reports the capability as missing. A probe with a capability
/// name beside it fails instead of reporting the capability missing when <see cref="HostCapabilities.RequiredVariable"/> lists the name.
/// </summary>
public static class FileSystemProbes
{
    /// <summary>The skip reason of a test that creates symbolic links.</summary>
    public const string SymbolicLinksUnavailableReason = "This system does not let the test create symbolic links.";

    /// <summary>The skip reason of a test that removes permissions from a file to make it unreadable or unwritable.</summary>
    public const string AccessDenialUnavailableReason = "File permissions do not stop this process from reading or writing files.";

    /// <summary>The skip reason of a test that needs file names that differ only in case to name different files.</summary>
    public const string CaseInsensitiveReason = "The temporary-file volume does not distinguish file names by case.";

    /// <summary>The skip reason of a test that needs a memory-backed <c>/dev/shm</c>.</summary>
    public const string SharedMemoryUnavailableReason = "/dev/shm is not a tmpfs here.";

    /// <summary>The skip reason of a test that needs the test output directory on a disk rather than in memory.</summary>
    public const string TestOutputNotOnDiskReason = "The test output directory is not on a disk.";

    /// <summary>The <see cref="HostCapabilities"/> name of <see cref="CanCreateSymbolicLinks"/>.</summary>
    public const string SymbolicLinksCapability = "symbolic-links";

    /// <summary>
    /// The <see cref="HostCapabilities"/> name of <see cref="CanDenyAccess"/> and of <see cref="PlatformProbes.IsUnprivilegedUnix"/>:
    /// file permissions bind the process.
    /// </summary>
    public const string AccessDenialCapability = "access-denial";

    /// <summary>The <see cref="HostCapabilities"/> name of <see cref="IsSharedMemoryTmpfs"/>.</summary>
    public const string SharedMemoryCapability = "shared-memory";

    private static readonly Lazy<bool> SymbolicLinks = new(ProbeSymbolicLinks);
    private static readonly Lazy<bool> AccessDenial = new(ProbeAccessDenial);
    private static readonly Lazy<bool> CaseSensitivity = new(ProbeCaseSensitivity);

    /// <summary>Gets a value indicating whether the process can create symbolic links. The probe runs once per process.</summary>
    /// <exception cref="InvalidOperationException">The process cannot and the run requires <see cref="SymbolicLinksCapability"/>.</exception>
    public static bool CanCreateSymbolicLinks =>
        HostCapabilities.Require(SymbolicLinksCapability, SymbolicLinks.Value, SymbolicLinksUnavailableReason);

    /// <summary>Gets a value indicating whether removing all permissions from a file makes it unreadable to the process. The probe runs once per process.</summary>
    /// <exception cref="InvalidOperationException">It does not and the run requires <see cref="AccessDenialCapability"/>.</exception>
    public static bool CanDenyAccess => HostCapabilities.Require(AccessDenialCapability, AccessDenial.Value, AccessDenialUnavailableReason);

    /// <summary>Gets a value indicating whether the temporary-file volume distinguishes file names by case. The probe runs once per process.</summary>
    public static bool IsCaseSensitive => CaseSensitivity.Value;

    /// <summary>Gets a value indicating whether the host is not Windows and <c>/dev/shm</c> is a tmpfs, a memory-backed file system.</summary>
    /// <exception cref="InvalidOperationException">It is not and the run requires <see cref="SharedMemoryCapability"/>.</exception>
    public static bool IsSharedMemoryTmpfs => HostCapabilities.Require(
        SharedMemoryCapability,
        !OperatingSystem.IsWindows() && Directory.Exists("/dev/shm") && new DriveInfo("/dev/shm").DriveFormat == "tmpfs",
        SharedMemoryUnavailableReason);

    /// <summary>Gets a value indicating whether the host is not Windows and the test output directory is on a disk, not on a tmpfs or ramfs.</summary>
    public static bool IsTestOutputOnDisk =>
        !OperatingSystem.IsWindows() && new DriveInfo(AppContext.BaseDirectory).DriveFormat is not ("tmpfs" or "ramfs");

    private static bool ProbeSymbolicLinks()
    {
        try
        {
            using var directory = new TemporaryDirectory();
            var target = Directory.CreateDirectory(Path.Combine(directory.Path, "target")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(directory.Path, "link"), target);
            return true;
        }
        catch (Exception exception) when (IsProbeFailure(exception))
        {
            return false;
        }
    }

    private static bool ProbeAccessDenial()
    {
        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            using var directory = new TemporaryDirectory();
            var file = Path.Combine(directory.Path, "probe.txt");
            File.WriteAllText(file, "probe");
            File.SetUnixFileMode(file, UnixFileMode.None);
            using var stream = File.OpenRead(file);
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch (Exception exception) when (IsProbeFailure(exception))
        {
            return false;
        }
    }

    private static bool ProbeCaseSensitivity()
    {
        try
        {
            using var directory = new TemporaryDirectory();
            File.WriteAllText(Path.Combine(directory.Path, "probe"), string.Empty);
            return !File.Exists(Path.Combine(directory.Path, "PROBE"));
        }
        catch (Exception exception) when (IsProbeFailure(exception))
        {
            return false;
        }
    }

    private static bool IsProbeFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException;
}
