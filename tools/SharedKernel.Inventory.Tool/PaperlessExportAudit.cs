using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks an independently identified native export, including bytes on disk rather than database records alone.</summary>
internal static class PaperlessExportAudit
{
    /// <summary>Verifies a quiescent operator-controlled export before passing it to the native importer.</summary>
    internal static async Task<Result> Check(string root, PaperlessReceipt receipt, string manifestDigest, string metadataDigest, int expectedCount, CancellationToken token)
    {
        if (expectedCount < 1)
        {
            return Result.Error("Supply the positive source document count from the retained receipt.");
        }

        try
        {
            var metadataBytes = await VerifiedArtifact.Read(root, "metadata.json", metadataDigest, 64 * 1024, token).ConfigureAwait(false);
            using var metadata = JsonDocument.Parse(metadataBytes);
            if (!MatchesFormat(metadata.RootElement))
            {
                return Result.Conflict("The native version or export encryption metadata disagreed with the qualified profile.");
            }

            await VerifiedArtifact.Verify(root, "manifest.json", manifestDigest, token).ConfigureAwait(false);
            var input = File.OpenRead(RepositoryPath.Parse("manifest.json").ResolveUnder(root));
            await using (input.ConfigureAwait(false))
            {
                return await VerifyEntries(input, root, receipt, expectedCount, token).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or JsonException or KeyNotFoundException or ArgumentException or FormatException)
        {
            return Result.Conflict("The native export could not be verified against its retained evidence.");
        }
    }

    private static bool MatchesFormat(JsonElement metadata)
    {
        var crypto = metadata.GetProperty("__crypto__");
        var salt = crypto.GetProperty("__salt_hex__").GetString();
        return metadata.GetProperty("version").GetString() == PaperlessService.NativeVersion && crypto.GetProperty("__key_algo__").GetString() == "pbkdf2_sha256"
            && crypto.GetProperty("__key_iters__").GetInt32() == 1_000_000 && crypto.GetProperty("__key_size__").GetInt32() == 32
            && salt is { Length: 32 } && salt.All(char.IsAsciiHexDigit);
    }

    private static async Task<Result> VerifyEntries(Stream source, string root, PaperlessReceipt receipt, int expectedCount, CancellationToken token)
    {
        var found = new HashSet<int>();
        var witnessed = false;
        var entries = JsonSerializer.DeserializeAsyncEnumerable(source, PaperlessExportJsonContext.Default.JsonElement, cancellationToken: token);
        await foreach (var entry in entries.ConfigureAwait(false))
        {
            if (entry.GetProperty("model").GetString() != "documents.document")
            {
                continue;
            }

            var id = entry.GetProperty("pk").GetInt32();
            if (id < 1 || !found.Add(id) || found.Count > expectedCount)
            {
                return Result.Conflict("The native manifest contains unexpected document identities.");
            }

            var fields = entry.GetProperty("fields");
            var original = entry.GetProperty("__exported_file_name__").GetString()!;
            var hash = fields.GetProperty("checksum").GetString()!;
            await VerifiedArtifact.Verify(root, original, hash, token).ConfigureAwait(false);
            if (id == receipt.DocumentId)
            {
                witnessed = string.Equals(hash, receipt.OriginalSha256, StringComparison.OrdinalIgnoreCase) && new FileInfo(RepositoryPath.Parse(original).ResolveUnder(root)).Length == receipt.OriginalBytes;
            }

            if (fields.GetProperty("archive_checksum").ValueKind != JsonValueKind.Null)
            {
                var archive = entry.GetProperty("__exported_archive_name__").GetString()!;
                await VerifiedArtifact.Verify(root, archive, fields.GetProperty("archive_checksum").GetString()!, token).ConfigureAwait(false);
            }
        }

        return witnessed && found.Count == expectedCount ? Result.Ok() : Result.Conflict("The retained original or source count disagreed with the export.");
    }
}
