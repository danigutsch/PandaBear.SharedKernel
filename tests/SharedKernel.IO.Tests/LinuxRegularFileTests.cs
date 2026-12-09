using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests;

/// <summary>Verifies Linux file handles and optional custody checks.</summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxRegularFileTests : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    [Fact]
    public void The_held_file_preserves_its_data_across_replacement_of_the_name()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var path = Path.Join(directory.Path, "parcel");
        File.WriteAllBytes(path, [17, 22]);
        using var handle = LinuxRegularFile.OpenRead(path);
        using var file = new FileStream(handle, FileAccess.Read);
        File.Move(path, path + ".old");
        File.WriteAllBytes(path, [51]);

        var originalStatus = LinuxFileEntry.ReadStatus(handle, LinuxFileEntry.Inode);
        file.ReadByte().ShouldBe(17);
        file.ReadByte().ShouldBe(22);
        file.ReadByte().ShouldBe(-1);
        using var replacingHandle = LinuxRegularFile.OpenRead(path);
        using var replacement = new FileStream(replacingHandle, FileAccess.Read);
        replacement.ReadByte().ShouldBe(51);
        var replacementStatus = LinuxFileEntry.ReadStatus(replacingHandle, LinuxFileEntry.Inode);
        replacementStatus.Device.ShouldBe(originalStatus.Device);
        replacementStatus.Inode.ShouldNotBe(originalStatus.Inode);
    }

    [Fact]
    public void A_private_file_needs_one_name_and_owner_only_access()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var path = Path.Join(directory.Path, "parcel");
        var alias = Path.Join(directory.Path, "another-name");
        File.WriteAllText(path, "synthetic input");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead);
        using var shared = LinuxRegularFile.OpenRead(path);
        shared.IsInvalid.ShouldBeFalse();
        Record.Exception(() => LinuxRegularFile.OpenRead(path, requireOwnerOnly: true).Dispose()).ShouldBeOfType<IOException>();
        File.SetUnixFileMode(path, UnixFileMode.UserRead);
        File.CreateHardLink(alias, path);
        using var aliasHandle = LinuxRegularFile.OpenRead(alias);
        aliasHandle.IsInvalid.ShouldBeFalse();
        Record.Exception(() => LinuxRegularFile.OpenRead(path, requireOwnerOnly: true).Dispose()).ShouldBeOfType<IOException>();
        File.Delete(alias);

        using var recovered = LinuxRegularFile.OpenRead(path, requireOwnerOnly: true);
        recovered.IsInvalid.ShouldBeFalse();
    }

    [Fact]
    public void Nonregular_and_invalid_names_are_refused()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var path = Path.Join(directory.Path, "parcel");
        File.WriteAllText(path, "content");
        var alias = Path.Join(directory.Path, "parcel-link");
        File.CreateSymbolicLink(alias, path);
        Record.Exception(() => LinuxRegularFile.OpenRead(alias).Dispose()).ShouldBeOfType<IOException>();
        Record.Exception(() => LinuxRegularFile.OpenRead(directory.Path).Dispose()).ShouldBeOfType<IOException>();
        Record.Exception(() => LinuxRegularFile.OpenRead("/dev/null").Dispose()).ShouldBeOfType<IOException>();
        Record.Exception(() => LinuxRegularFile.OpenRead(path + ".missing").Dispose()).ShouldBeOfType<IOException>();
        Record.Exception(() => LinuxRegularFile.OpenRead(path + "\0suffix").Dispose()).ShouldBeOfType<ArgumentException>();
        Record.Exception(() => LinuxRegularFile.OpenRead(string.Empty).Dispose()).ShouldBeOfType<ArgumentException>();
        Record.Exception(() => LinuxFileEntry.OpenFlags(Architecture.Wasm, directory: false)).ShouldBeOfType<PlatformNotSupportedException>();
    }

    [Fact]
    public void The_reader_requires_metadata_from_a_live_handle_and_checks_each_requested_field()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        using var entry = LinuxFileEntry.OpenAt(-100, "/proc/self/status", directory: false, requireInode: true);
        using var invalid = new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(-1), ownsHandle: false);
        const uint birthTime = 0x800;
        Action readMissingField = () => LinuxFileEntry.ReadStatus(entry, birthTime);
        Action readClosedDescriptor = () => LinuxFileEntry.ReadStatus(invalid, LinuxFileEntry.Inode);

        readMissingField.ShouldThrow<IOException>();
        readClosedDescriptor.ShouldThrow<IOException>();
    }

    [Theory]
    [InlineData(Architecture.X64, 0x20000, 0x10000)]
    [InlineData(Architecture.Arm64, 0x8000, 0x4000)]
    [InlineData(Architecture.Ppc64le, 0x8000, 0x4000)]
    public void Uses_the_native_open_flags_for_the_machine(Architecture architecture, int noFollow, int directoryOnly)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        const int closeOnExec = 0x80000;
        const int nonBlockingNoControllingTerminal = 0x900;
        LinuxFileEntry.OpenFlags(architecture, directory: false).ShouldBe(noFollow | closeOnExec | nonBlockingNoControllingTerminal);
        LinuxFileEntry.OpenFlags(architecture, directory: true).ShouldBe(noFollow | closeOnExec | directoryOnly);
    }
}
