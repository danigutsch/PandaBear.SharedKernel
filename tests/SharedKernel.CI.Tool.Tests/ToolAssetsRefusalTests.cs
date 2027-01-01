using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Tests the arguments and downloads that <c>pack-tool-assets</c> and <c>verify-tool-assets</c> refuse, and the outcomes that differ by input.</summary>
[TestScope(TestScope.Component)]
public sealed class ToolAssetsRefusalTests
{
    private const string Revision = "0123456789abcdef0123456789abcdef01234567";
    private const string Version = "1.2.3-alpha.4.1";
    private const string ArchiveName = "tool-assets-linux-x64.tar";

    [Theory]
    [InlineData("1.2 3", Revision, "linux-x64", "version")]
    [InlineData(Version, "0123", "linux-x64", "revision")]
    [InlineData(Version, Revision, "Linux X64", "platform")]
    public async Task Packing_refuses_an_argument_that_is_not_valid(string version, string revision, string platform, string named)
    {
        // Arrange
        using var scope = new ToolAssetsScope();

        // Act
        var result = await scope.Pack(version, revision, platform);

        // Assert
        result.ShouldFail(2, named);
        File.Exists(scope.Manifest).ShouldBeFalse("A refused argument leaves no manifest.");
    }

    [Fact]
    public async Task Packing_one_file_reports_one_file()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        File.Delete(Path.Combine(scope.Input, "libe_sqlite3.so"));

        // Act
        var result = await scope.Pack();

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("1 file.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verifying_with_the_pinned_hash_in_upper_case_succeeds()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();
        var archive = await File.ReadAllBytesAsync(scope.Archive, TestContext.Current.CancellationToken);

        // Act
        var result = await scope.Verify(Convert.ToHexString(SHA256.HashData(archive)));

        // Assert
        packed.ShouldSucceed();
        result.ShouldSucceed();
    }

    [Fact]
    public async Task Verifying_refuses_a_manifest_that_is_not_JSON()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();
        await File.WriteAllTextAsync(scope.Manifest, "not json", TestContext.Current.CancellationToken);

        // Act
        var result = await scope.Verify();

        // Assert
        packed.ShouldSucceed();
        result.ShouldFail(2, "is not a valid tool assets manifest");
    }

    [Fact]
    public async Task Verifying_refuses_a_manifest_without_the_file_hashes()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();
        await scope.EditManifest(static manifest => manifest.Remove("files"));

        // Act
        var result = await scope.Verify();

        // Assert
        packed.ShouldSucceed();
        result.ShouldFail(2, "it needs archive and files");
    }

    [Fact]
    public async Task Verifying_refuses_a_manifest_that_does_not_list_the_archive()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();
        await scope.EditManifest(static manifest => manifest["archive"] = new JsonObject());

        // Act
        var result = await scope.Verify();

        // Assert
        packed.ShouldSucceed();
        result.ShouldFail(2, $"does not list {ArchiveName}");
    }

    [Fact]
    public async Task Verifying_names_a_file_whose_hash_differs_from_the_manifest()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();
        await scope.EditManifest(static manifest => manifest["files"]!["inventory"] = new string('0', 64));

        // Act
        var result = await scope.Verify();

        // Assert
        packed.ShouldSucceed();
        result.ShouldFail(2, "inventory in the archive does not match its SHA-256 hash");
    }

    [Fact]
    public async Task Verifying_names_a_file_the_manifest_does_not_list()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();
        await scope.EditManifest(static manifest => manifest["files"]!.AsObject().Remove("inventory"));

        // Act
        var result = await scope.Verify();

        // Assert
        packed.ShouldSucceed();
        result.ShouldFail(2, "inventory in the archive is not listed");
    }

    [Fact]
    public async Task Verifying_names_a_listed_file_that_the_archive_lacks()
    {
        // Arrange
        using var scope = new ToolAssetsScope();
        var packed = await scope.Pack();
        await scope.EditManifest(static manifest => manifest["files"]!["missing-tool"] = new string('0', 64));

        // Act
        var result = await scope.Verify();

        // Assert
        packed.ShouldSucceed();
        result.ShouldFail(2, "missing-tool is listed by");
    }
}
