using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// Tests <c>pack-tool-assets</c> and <c>verify-tool-assets</c>, which publish the files of a built tool beside a candidate
/// and let a consumer check a download against one pinned hash.
/// </summary>
[TestScope(TestScope.Component)]
public sealed class ToolAssetsTests
{
    private const string Revision = "0123456789abcdef0123456789abcdef01234567";
    private const string Version = "1.2.3-alpha.4.1";

    [Fact]
    public async Task Packing_the_same_files_twice_gives_the_same_archive_and_manifest()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var second = Path.Combine(scope.Base, "again");
        var first = await scope.Pack();
        File.SetLastWriteTimeUtc(Path.Combine(scope.Input, "inventory"), new DateTime(2020, 5, 17, 0, 0, 0, DateTimeKind.Utc));

        // Act
        var again = await RepositoryToolInvocation.Run(
            scope.Base,
            ["pack-tool-assets", "--input", scope.Input, "--output", second, "--version", Version, "--revision", Revision, "--platform", "linux-x64"],
            new ProcessLog().Run,
            TestContext.Current.CancellationToken);

        // Assert
        first.ShouldSucceed();
        again.ShouldSucceed();
        var firstArchive = await File.ReadAllBytesAsync(scope.Archive, TestContext.Current.CancellationToken);
        var secondArchive = await File.ReadAllBytesAsync(Path.Combine(second, "tool-assets-linux-x64.tar"), TestContext.Current.CancellationToken);
        secondArchive.ShouldBe(firstArchive, "Times and order do not reach the archive.");
        var firstManifest = await File.ReadAllBytesAsync(scope.Manifest, TestContext.Current.CancellationToken);
        var secondManifest = await File.ReadAllBytesAsync(Path.Combine(second, "tool-assets.json"), TestContext.Current.CancellationToken);
        secondManifest.ShouldBe(firstManifest);
    }

    [Fact]
    public async Task The_archive_holds_the_files_in_name_order_and_keeps_the_executable_bit()
    {
        // Arrange
        using var scope = new ToolAssetsScope();

        // Act
        var result = await scope.Pack();

        // Assert
        result.ShouldSucceed();
        var bytes = await File.ReadAllBytesAsync(scope.Archive, TestContext.Current.CancellationToken);
        var entries = CandidateTarEntries.Read(bytes);
        string[] names = [.. entries.Select(static entry => entry.Name)];
        names.ShouldBe(["inventory", "libe_sqlite3.so"]);
        entries[0].Mode.ShouldBe(ToolAssetsScope.PackedExecutableMode);
        entries[1].Mode.ShouldBe(ToolAssetsScope.PackedDataMode);
        foreach (var entry in entries)
        {
            entry.Uid.ShouldBe(0);
            entry.Gid.ShouldBe(0);
            entry.Type.ShouldBe(TarEntryType.RegularFile);
        }
    }

    [Fact]
    public async Task The_manifest_records_the_revision_version_platform_and_each_hash()
    {
        // Arrange
        using var scope = new ToolAssetsScope();

        // Act
        var result = await scope.Pack();

        // Assert
        result.ShouldSucceed();
        var json = await File.ReadAllTextAsync(scope.Manifest, TestContext.Current.CancellationToken);
        var manifest = JsonNode.Parse(json)!.AsObject();
        manifest["libraryRevision"]!.GetValue<string>().ShouldBe(Revision);
        manifest["packageVersion"]!.GetValue<string>().ShouldBe(Version);
        manifest["platform"]!.GetValue<string>().ShouldBe("linux-x64");
        var archive = await File.ReadAllBytesAsync(scope.Archive, TestContext.Current.CancellationToken);
        manifest["archive"]!["tool-assets-linux-x64.tar"]!.GetValue<string>().ShouldBe(Convert.ToHexStringLower(SHA256.HashData(archive)));
        manifest["files"]!["libe_sqlite3.so"]!.GetValue<string>().ShouldBe(Convert.ToHexStringLower(SHA256.HashData(ToolAssetsScope.Library)));
    }

    [Fact]
    public async Task Verifying_an_unchanged_archive_against_the_manifest_succeeds()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();

        // Act
        var result = await scope.Verify();

        // Assert
        packed.ShouldSucceed();
        result.ShouldSucceed();
    }

    [Fact]
    public async Task Verifying_a_changed_archive_fails_and_names_it()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();
        await File.AppendAllTextAsync(scope.Archive, "tampered", TestContext.Current.CancellationToken);

        // Act
        var result = await scope.Verify();

        // Assert
        packed.ShouldSucceed();
        result.ShouldFail(2, "tool-assets-linux-x64.tar does not match its SHA-256 hash");
    }

    [Fact]
    public async Task Verifying_against_a_different_pinned_hash_fails()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            ["verify-tool-assets", "--manifest", scope.Manifest, "--archive", scope.Archive, "--sha256", new string('0', 64)],
            new ProcessLog().Run,
            TestContext.Current.CancellationToken);

        // Assert
        packed.ShouldSucceed();
        result.ShouldFail(2, "does not match the pinned SHA-256");
    }

    [Fact]
    public async Task Packing_refuses_an_input_directory_with_a_subdirectory()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        Directory.CreateDirectory(Path.Combine(scope.Input, "nested"));

        // Act
        var result = await scope.Pack();

        // Assert
        result.ShouldFail(2, "nested");
        File.Exists(scope.Archive).ShouldBeFalse("A refused input leaves no archive.");
    }

    [Fact]
    public async Task Packing_refuses_an_empty_input_directory()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        foreach (var file in Directory.GetFiles(scope.Input))
        {
            File.Delete(file);
        }

        // Act
        var result = await scope.Pack();

        // Assert
        result.ShouldFail(2, "no files");
    }
}
