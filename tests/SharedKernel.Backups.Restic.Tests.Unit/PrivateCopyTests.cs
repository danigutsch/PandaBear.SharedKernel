using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests where the copy of a checked program may be.</summary>
[Trait(TestTraitNames.CapabilityName, "ResticInvocation")]
[SupportedOSPlatform("linux")]
public sealed class PrivateCopyTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    [LinuxFact]
    public void A_copy_is_private_and_is_removed()
    {
        // Act
        var copy = PrivateCopy.Create(_directory.Path, [1], "program", UnixFileMode.UserRead, TestContext.Current.CancellationToken);

        // Assert
        File.GetUnixFileMode(Path.GetDirectoryName(copy.Path)!).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        copy.Dispose();
        Directory.EnumerateFileSystemEntries(_directory.Path).ShouldBeEmpty();
    }

    [LinuxFact]
    public void A_copy_stays_in_the_checked_directory_when_a_link_to_it_changes()
    {
        // Arrange
        var target = Directory.CreateDirectory(Path.Join(FilePaths.ResolveLinks(_directory.Path), "target"));
        var link = Path.Join(_directory.Path, "link");
        Directory.CreateSymbolicLink(link, target.FullName);

        // Act
        using var copy = PrivateCopy.Create(link, [1], "program", UnixFileMode.UserRead, TestContext.Current.CancellationToken);

        // Assert
        Path.GetDirectoryName(Path.GetDirectoryName(copy.Path)).ShouldBe(target.FullName);
    }

    [LinuxFact]
    public void A_copy_in_a_directory_where_others_can_replace_it_is_refused()
    {
        // Arrange
        var shared = Directory.CreateDirectory(Path.Join(_directory.Path, "shared"));
        shared.UnixFileMode |= UnixFileMode.OtherWrite;
        var create = () => PrivateCopy.Create(shared.FullName, [1], "program", UnixFileMode.UserRead, TestContext.Current.CancellationToken);

        // Act
        create.ShouldThrow<InvalidOperationException>();

        // Assert
        shared.EnumerateFileSystemInfos().ShouldBeEmpty();
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
