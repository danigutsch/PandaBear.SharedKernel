namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests the glibc calls that make a replacement durable.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class LinuxFileSystemTests
{
    [Fact]
    public void A_directory_is_flushed_to_disk_or_skipped_where_that_is_not_possible()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act
        LinuxFileSystem.FlushDirectory(directory.Path);

        // Assert
        Directory.Exists(directory.Path).ShouldBeTrue();
    }

    [LinuxFact]
    public void A_missing_directory_cannot_be_flushed()
    {
        // Act
        var flush = () => LinuxFileSystem.FlushDirectory("/no/such/directory");

        // Assert
        flush.ShouldThrow<IOException>();
    }
}
