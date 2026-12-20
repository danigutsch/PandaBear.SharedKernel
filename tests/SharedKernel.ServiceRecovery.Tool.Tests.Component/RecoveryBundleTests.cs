using System.Formats.Tar;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Exercises the encrypted archive's exact file contract before any target storage is touched.</summary>
public sealed class RecoveryBundleTests
{
    [Fact]
    public async Task Round_trips_the_database_repository_configuration_and_versioned_manifest()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var input = Directory.CreateDirectory(Path.Join(root.Path, "capture")).FullName;
        var output = Directory.CreateDirectory(Path.Join(root.Path, "restore")).FullName;
        var archive = Path.Join(root.Path, "aggregate.tar");
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Join(input, RecoveryBundle.Manifest), """{"version":1}""", ct);
        await File.WriteAllTextAsync(Path.Join(input, RecoveryBundle.Database), "pg-archive-content", ct);
        foreach (var member in new[] { RecoveryBundle.Config, RecoveryBundle.Data })
        {
            RecoveryTar.Write(Path.Join(input, member), new PaxTarEntry(TarEntryType.RegularFile, "stored-file"));
        }

        await RecoveryBundle.Pack(input, archive, ct);
        var manifest = await RecoveryBundle.Unpack(archive, output, ct);

        var version = (int?)manifest["version"];

        // Act
        var database = await File.ReadAllTextAsync(Path.Join(output, RecoveryBundle.Database), ct);

        // Assert
        version.ShouldBe(1);
        database.ShouldBe("pg-archive-content");
        foreach (var member in new[] { RecoveryBundle.Config, RecoveryBundle.Data })
        {
            var restored = await File.ReadAllBytesAsync(Path.Join(output, member), ct);
            restored.ShouldBe(await File.ReadAllBytesAsync(Path.Join(input, member), ct));
        }
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("incomplete")]
    [InlineData("repeated")]
    public async Task Refuses_noncanonical_member_sets(string shape)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "input.tar");
        var entries = shape switch
        {
            "unknown" => new[] { new PaxTarEntry(TarEntryType.RegularFile, "unexpected") },
            "incomplete" => [],
            _ => [new PaxTarEntry(TarEntryType.RegularFile, RecoveryBundle.Database), new PaxTarEntry(TarEntryType.RegularFile, RecoveryBundle.Database)]
        };
        RecoveryTar.Write(path, entries);

        // Act
        Func<Task> unpack = async () => await RecoveryBundle.Unpack(path, root.Path, TestContext.Current.CancellationToken);

        // Assert
        await unpack.ShouldThrow<RecoveryException>();
    }

    [Fact]
    public async Task Refuses_a_filesystem_link_in_repository_data_before_encryption()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        RecoveryTar.Write(Path.Join(root.Path, RecoveryBundle.Data), new PaxTarEntry(TarEntryType.SymbolicLink, "shortcut") { LinkName = "another-file" });
        var destination = Path.Join(root.Path, "bundle.tar");

        // Act
        Func<Task> pack = async () => await RecoveryBundle.Pack(root.Path, destination, TestContext.Current.CancellationToken);

        // Assert
        await pack.ShouldThrow<RecoveryException>();

        File.Exists(destination).ShouldBeFalse();
    }
}
