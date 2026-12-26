using System.Net.Sockets;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Verifies the status of held handles and of paths on Unix.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class UnixFileStatusTests : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly TemporaryDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    [UnixFact]
    public void A_held_file_reports_its_type_owner_mode_and_link_count()
    {
        // Arrange
        var path = UnixFiles.Create(directory.Path, "parcel", OwnerOnly);
        File.CreateHardLink(Path.Join(directory.Path, "alias"), path);
        using var handle = File.OpenHandle(path);

        // Act
        var status = UnixFileStatus.Read(handle);

        // Assert
        status.Type.ShouldBe(UnixFileType.RegularFile);
        status.Mode.ShouldBe(OwnerOnly);
        status.IsOwnerOnly.ShouldBeTrue();
        status.IsOwnedByCurrentUser.ShouldBeTrue();
        status.LinkCount.ShouldBe(2UL);
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public void A_system_without_statx_is_an_unsupported_platform()
    {
        // Act
        Action call = () => LinuxFileEntry.WithStatx(static () => throw new EntryPointNotFoundException("statx"));

        // Assert
        call.ShouldThrow<PlatformNotSupportedException>().InnerException.ShouldBeOfType<EntryPointNotFoundException>();
    }

    [UnixFact]
    public void A_held_file_keeps_its_identity_when_its_name_is_reused()
    {
        // Arrange
        var path = UnixFiles.Create(directory.Path, "parcel", OwnerOnly);
        using var handle = File.OpenHandle(path);
        var before = UnixFileStatus.ReadPath(path);
        File.Move(path, path + ".old");
        UnixFiles.Create(directory.Path, "parcel", OwnerOnly);

        // Act
        var held = UnixFileStatus.Read(handle);
        var named = UnixFileStatus.ReadPath(path);

        // Assert
        held.Inode.ShouldBe(before.Inode);
        held.Device.ShouldBe(before.Device);
        named.Inode.ShouldNotBe(before.Inode);
    }

    [UnixFact]
    public void The_change_time_shows_a_write_whose_time_was_set_back()
    {
        // Arrange
        var path = UnixFiles.Create(directory.Path, "parcel", OwnerOnly);
        var written = File.GetLastWriteTimeUtc(path);
        var before = UnixFileStatus.ReadPath(path).ChangeTime;

        // Act
        // WHY: The clock of the file system can stand still for a few milliseconds.
        for (var start = Environment.TickCount64; UnixFileStatus.ReadPath(path).ChangeTime == before && Environment.TickCount64 - start < 2000;)
        {
            File.WriteAllText(path, "changed");
            File.SetLastWriteTimeUtc(path, written);
        }

        var isLater = UnixFileStatus.ReadPath(path).ChangeTime > before;
        var isRead = before > DateTimeOffset.UnixEpoch;

        // Assert
        File.GetLastWriteTimeUtc(path).ShouldBe(written);
        isLater.ShouldBeTrue();
        isRead.ShouldBeTrue();
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupRead)]
    [InlineData(UnixFileMode.GroupWrite)]
    [InlineData(UnixFileMode.OtherRead)]
    [InlineData(UnixFileMode.OtherExecute)]
    public void Any_permission_for_group_or_others_is_not_owner_only(UnixFileMode extra)
    {
        // Arrange
        var path = UnixFiles.Create(directory.Path, "parcel", OwnerOnly | extra);

        // Act
        var status = UnixFileStatus.ReadPath(path);

        // Assert
        status.Mode.ShouldBe(OwnerOnly | extra);
        status.IsOwnerOnly.ShouldBeFalse();
    }

    [UnixFact]
    public void A_path_describes_a_link_a_directory_a_device_and_a_socket_without_opening_them()
    {
        // Arrange
        var link = Path.Join(directory.Path, "link");
        File.CreateSymbolicLink(link, Path.Join(directory.Path, "nowhere"));
        var name = Path.Join(directory.Path, "s");
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(name));

        // Act
        UnixFileType[] types = [.. new[] { link, directory.Path, "/dev/null", name }.Select(static path => UnixFileStatus.ReadPath(path).Type)];

        // Assert
        types.ShouldBe([UnixFileType.SymbolicLink, UnixFileType.Directory, UnixFileType.CharacterDevice, UnixFileType.Socket]);
    }

    [UnprivilegedUnixFact]
    public void An_entry_of_another_user_is_not_the_current_users()
    {
        // Act
        var status = UnixFileStatus.ReadPath("/");

        // Assert
        status.Owner.ShouldBe(0U);
        status.IsOwnedByCurrentUser.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0x1180, UnixFileType.NamedPipe)]
    [InlineData(0x6180, UnixFileType.BlockDevice)]
    [InlineData(0xF180, UnixFileType.Unknown)]
    public void Each_type_bit_pattern_is_named(uint mode, UnixFileType expected)
    {
        // Act
        var status = new UnixFileStatus(mode, owner: 0, linkCount: 1, device: 0, inode: 0);

        // Assert
        status.Type.ShouldBe(expected);
        status.Mode.ShouldBe(OwnerOnly);
    }

    [Fact]
    public void Each_field_is_read_from_its_place_in_the_mac_structure()
    {
        // Arrange
        // WHY: struct stat of <sys/stat.h> with 64-bit inodes: st_dev, st_mode, st_nlink, st_ino, st_uid, st_gid, st_rdev, and at 64 st_ctimespec.
        var structure = new byte[MacFileStatus.Size];
        Array.Fill(structure, (byte)0xEE);
        byte[] fields =
        [
            0x04, 0x03, 0x02, 0x01,
            0xA0, 0x81,
            0x02, 0x00,
            0x18, 0x17, 0x16, 0x15, 0x14, 0x13, 0x12, 0x11,
            0xF5, 0x01, 0x00, 0x00,
            0x14, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00,
        ];
        byte[] changed =
        [
            0x00, 0xCA, 0x9A, 0x3B, 0x00, 0x00, 0x00, 0x00,
            0xF4, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];
        fields.CopyTo(structure, 0);
        changed.CopyTo(structure, 64);

        // Act
        var status = MacFileStatus.Describe(structure);

        // Assert
        status.Device.ShouldBe(0x01020304UL);
        status.Type.ShouldBe(UnixFileType.RegularFile);
        status.Mode.ShouldBe(OwnerOnly | UnixFileMode.GroupRead);
        status.LinkCount.ShouldBe(2UL);
        status.Inode.ShouldBe(0x1112131415161718UL);
        status.Owner.ShouldBe(501U);
        status.ChangeTime.ShouldBe(DateTimeOffset.FromUnixTimeSeconds(1_000_000_000).AddTicks(5));
    }

    [UnprivilegedUnixFact]
    public void An_entry_behind_a_closed_directory_is_an_error_and_not_reported_as_missing()
    {
        // Arrange
        var closed = Directory.CreateDirectory(Path.Join(directory.Path, "closed"));
        UnixFiles.Create(closed.FullName, "parcel", OwnerOnly);
        closed.UnixFileMode = UnixFileMode.None;

        // Act
        var failure = Record.Exception(() => UnixFileStatus.ReadPath(Path.Join(closed.FullName, "parcel")));
        closed.UnixFileMode = OwnerOnly | UnixFileMode.UserExecute;

        // Assert
        failure.ShouldBeOfType<IOException>().Message.ShouldContain("could not be read", StringComparison.Ordinal);
    }

    [UnixFact]
    public void Missing_entries_invalid_names_and_invalid_handles_are_refused()
    {
        // Arrange
        var file = UnixFiles.Create(directory.Path, "parcel", OwnerOnly);
        using var invalid = new SafeFileHandle(new IntPtr(-1), ownsHandle: false);
        var closed = File.OpenHandle(file);
        closed.Dispose();

        // Act
        Exception?[] missing = [.. new[] { file + ".missing", Path.Join(file, "child") }.Select(static path => Record.Exception(() => UnixFileStatus.ReadPath(path)))];
        Exception?[] names = [.. new[] { string.Empty, "name\0suffix" }.Select(static path => Record.Exception(() => UnixFileStatus.ReadPath(path)))];
        var invalidHandle = Record.Exception(() => UnixFileStatus.Read(invalid));
        var closedHandle = Record.Exception(() => UnixFileStatus.Read(closed));

        // Assert
        missing.ShouldAllSatisfy(static exception => exception.ShouldBeOfType<FileNotFoundException>());
        names.ShouldAllSatisfy(static exception => exception.ShouldBeOfType<ArgumentException>());
        invalidHandle.ShouldBeOfType<IOException>();
        closedHandle.ShouldBeOfType<ObjectDisposedException>();
    }
}
