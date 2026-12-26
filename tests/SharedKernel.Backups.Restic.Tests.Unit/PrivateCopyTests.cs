using System.Runtime.Versioning;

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
