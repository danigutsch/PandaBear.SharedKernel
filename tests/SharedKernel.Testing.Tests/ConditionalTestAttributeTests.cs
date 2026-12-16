using System.Reflection;
using SharedKernel.Testing.Playwright;

namespace SharedKernel.Testing.Tests;

/// <summary>
/// Tests that each named conditional test attribute sets the skip condition and reason of its probe, as xUnit reads them from
/// the attribute instance, and that the probes report the host as the operating system does.
/// </summary>
[TestScope(TestScope.Unit)]
public sealed class ConditionalTestAttributeTests
{
    /// <summary>Every shared conditional attribute with the probe, condition, and reason it must set.</summary>
    public static TheoryData<FactAttribute, Type, string, string> Attributes => new()
    {
        { new LinuxFactAttribute(), typeof(PlatformProbes), nameof(PlatformProbes.IsLinux), PlatformProbes.NotLinuxReason },
        { new LinuxTheoryAttribute(), typeof(PlatformProbes), nameof(PlatformProbes.IsLinux), PlatformProbes.NotLinuxReason },
        { new UnixFactAttribute(), typeof(PlatformProbes), nameof(PlatformProbes.IsUnix), PlatformProbes.NotUnixReason },
        { new UnixTheoryAttribute(), typeof(PlatformProbes), nameof(PlatformProbes.IsUnix), PlatformProbes.NotUnixReason },
        { new UnprivilegedUnixFactAttribute(), typeof(PlatformProbes), nameof(PlatformProbes.IsUnprivilegedUnix), PlatformProbes.PermissionsNotBindingReason },
        { new SymbolicLinkFactAttribute(), typeof(FileSystemProbes), nameof(FileSystemProbes.CanCreateSymbolicLinks), FileSystemProbes.SymbolicLinksUnavailableReason },
        { new SymbolicLinkTheoryAttribute(), typeof(FileSystemProbes), nameof(FileSystemProbes.CanCreateSymbolicLinks), FileSystemProbes.SymbolicLinksUnavailableReason },
        { new AccessDenialFactAttribute(), typeof(FileSystemProbes), nameof(FileSystemProbes.CanDenyAccess), FileSystemProbes.AccessDenialUnavailableReason },
        { new SharedMemoryFactAttribute(), typeof(FileSystemProbes), nameof(FileSystemProbes.IsSharedMemoryTmpfs), FileSystemProbes.SharedMemoryUnavailableReason },
        { new SharedMemoryTheoryAttribute(), typeof(FileSystemProbes), nameof(FileSystemProbes.IsSharedMemoryTmpfs), FileSystemProbes.SharedMemoryUnavailableReason },
        { new UnixToolsFactAttribute(), typeof(UnixTools), nameof(UnixTools.IsAvailable), UnixTools.UnavailableReason },
        { new UnixToolsTheoryAttribute(), typeof(UnixTools), nameof(UnixTools.IsAvailable), UnixTools.UnavailableReason },
        { new PowerShellFactAttribute(), typeof(PowerShell), nameof(PowerShell.IsAvailable), PowerShell.UnavailableReason },
        { new PowerShellTheoryAttribute(), typeof(PowerShell), nameof(PowerShell.IsAvailable), PowerShell.UnavailableReason },
        { new ChromiumFactAttribute(), typeof(Chromium), nameof(Chromium.IsInstalled), Chromium.NotInstalledReason },
        { new ChromiumTheoryAttribute(), typeof(Chromium), nameof(Chromium.IsInstalled), Chromium.NotInstalledReason },
    };

    [Theory]
    [MemberData(nameof(Attributes))]
    public static void Attribute_skips_unless_its_probe_holds(FactAttribute attribute, Type probe, string condition, string reason)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(attribute);
        ArgumentNullException.ThrowIfNull(probe);

        // Act
        var property = probe.GetProperty(condition, BindingFlags.Public | BindingFlags.Static);

        // Assert
        attribute.SkipType.ShouldBe(probe);
        attribute.SkipUnless.ShouldBe(condition);
        attribute.SkipWhen.ShouldBeNull("xUnit rejects a test that sets both SkipUnless and SkipWhen.");
        attribute.Skip.ShouldBe(reason);
        property.ShouldNotBeNull("xUnit reads the condition as a public static property of SkipType.").PropertyType.ShouldBe(typeof(bool));
    }

    [Fact]
    public static void Attribute_keeps_the_source_location_of_the_test()
    {
        // Act
        var attribute = new LinuxFactAttribute();

        // Assert
        attribute.SourceFilePath.ShouldNotBeNull().ShouldEndWith(nameof(ConditionalTestAttributeTests) + ".cs", StringComparison.Ordinal);
        attribute.SourceLineNumber.ShouldNotBeNull().ShouldBeGreaterThan(0);
    }

    [Fact]
    public static void Platform_probes_report_the_operating_system()
    {
        // Act
        bool[] probes = [PlatformProbes.IsLinux, PlatformProbes.IsUnix, PlatformProbes.IsUnprivilegedUnix];

        // Assert
        probes.ShouldBe([OperatingSystem.IsLinux(), !OperatingSystem.IsWindows(), !OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess]);
    }

    [Fact]
    public static void Unix_tools_are_available_only_when_every_tool_exists()
    {
        // Arrange
        string[] tools = [UnixTools.Shell, UnixTools.Cat, UnixTools.Env, UnixTools.Head, UnixTools.Yes];

        // Act
        var available = UnixTools.IsAvailable;

        // Assert
        available.ShouldBe(tools.All(File.Exists));
    }

    [Fact]
    public static void Memory_and_disk_probes_read_the_drive_formats_of_a_unix_host()
    {
        // Arrange
        var unix = !OperatingSystem.IsWindows();
        var sharedMemory = unix && Directory.Exists("/dev/shm") && new DriveInfo("/dev/shm").DriveFormat == "tmpfs";
        var disk = unix && new DriveInfo(AppContext.BaseDirectory).DriveFormat is not ("tmpfs" or "ramfs");

        // Act
        bool[] probes = [FileSystemProbes.IsSharedMemoryTmpfs, FileSystemProbes.IsTestOutputOnDisk];

        // Assert
        probes.ShouldBe([sharedMemory, disk]);
    }
}
