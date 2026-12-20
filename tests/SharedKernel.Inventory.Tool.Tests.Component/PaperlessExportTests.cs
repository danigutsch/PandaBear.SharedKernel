using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the monolithic native 3.4.2 export shape, independent identity and referential file checks.</summary>
public sealed class PaperlessExportTests
{
    [Theory]
    [InlineData("valid", true)]
    [InlineData("manifest-hash", false)]
    [InlineData("metadata-hash", false)]
    [InlineData("unencrypted", false)]
    [InlineData("version", false)]
    [InlineData("weak-key", false)]
    [InlineData("algorithm", false)]
    [InlineData("key-size", false)]
    [InlineData("salt", false)]
    [InlineData("expected-zero", false)]
    [InlineData("count", false)]
    [InlineData("duplicate", false)]
    [InlineData("unknown-id", false)]
    [InlineData("missing-original", false)]
    [InlineData("original", false)]
    [InlineData("archive", false)]
    [InlineData("receipt-hash", false)]
    [InlineData("receipt-size", false)]
    [InlineData("traversal", false)]
    public async Task Validates_native_files_and_independent_source_evidence(string fault, bool valid)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        const string original = "Synthetic original";
        const string pdf = "Synthetic OCR PDF";
        var receipt = new PaperlessReceipt("ops.sops.yaml#token", fault == "unknown-id" ? 9 : 1, fault == "receipt-size" ? 7 : original.Length,
            fault == "receipt-hash" ? PaperlessExportFixture.Digest("wrong") : PaperlessExportFixture.Digest(original));
        var crypto = new JsonObject
        {
            ["__key_algo__"] = fault == "algorithm" ? "other" : "pbkdf2_sha256",
            ["__key_iters__"] = fault == "weak-key" ? 1 : 1_000_000,
            ["__key_size__"] = fault == "key-size" ? 16 : 32,
            ["__salt_hex__"] = new string(fault == "salt" ? 'x' : 'a', 32)
        };
        var metadata = new JsonObject { ["version"] = fault == "version" ? "2.20.1" : PaperlessService.NativeVersion, ["__crypto__"] = fault == "unencrypted" ? null : crypto };
        var document = new JsonObject
        {
            ["model"] = "documents.document",
            ["pk"] = 1,
            ["fields"] = new JsonObject { ["checksum"] = PaperlessExportFixture.Digest(original), ["archive_checksum"] = PaperlessExportFixture.Digest(pdf) },
            ["__exported_file_name__"] = fault == "traversal" ? "../original" : "One original.txt",
            ["__exported_archive_name__"] = "One archive.pdf"
        };
        var second = new JsonObject
        {
            ["model"] = "documents.document",
            ["pk"] = fault == "duplicate" ? 1 : 2,
            ["fields"] = new JsonObject { ["checksum"] = PaperlessExportFixture.Digest(original), ["archive_checksum"] = null },
            ["__exported_file_name__"] = "One original.txt"
        };
        var entries = new JsonArray(new JsonObject { ["model"] = "auth.user" }, document, second).ToJsonString();
        await PaperlessExportFixture.Write(root.Path, "manifest.json", entries);
        await PaperlessExportFixture.Write(root.Path, "metadata.json", metadata.ToJsonString());
        if (fault != "missing-original")
        {
            await PaperlessExportFixture.Write(root.Path, "One original.txt", fault == "original" ? "changed" : original);
        }

        await PaperlessExportFixture.Write(root.Path, "One archive.pdf", fault == "archive" ? "changed" : pdf);

        // Act
        var result = await PaperlessExportAudit.Check(root.Path, receipt, PaperlessExportFixture.Digest(fault == "manifest-hash" ? "other" : entries),
            PaperlessExportFixture.Digest(fault == "metadata-hash" ? "other" : metadata.ToJsonString()), fault switch { "expected-zero" => 0, "count" => 1, _ => 2 }, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(valid);
    }
}
