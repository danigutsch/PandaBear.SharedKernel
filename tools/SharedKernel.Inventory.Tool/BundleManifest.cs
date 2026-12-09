using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the versioned expected-file manifest for offline storage verification.</summary>
internal static class BundleManifest
{
    /// <summary>Reads a bounded UTF-8 object with unique file names and optional SHA-256 values.</summary>
    /// <exception cref="InvalidDataException">The manifest exceeds its limit or has an invalid shape or version.</exception>
    internal static async Task<Dictionary<string, string?>> Read(Stream input, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadToEnd(input, 4 * 1024 * 1024, ct).ConfigureAwait(false) ?? throw new InvalidDataException();
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 3 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.GetPropertyCount() != 2 || !root.TryGetProperty("version", out var version) ||
            !version.TryGetInt32(out var number) || number != 1 || !root.TryGetProperty("files", out var members) || members.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException();
        }

        return members.EnumerateObject().ToDictionary(member => member.Name, member => member.Value.GetString(), StringComparer.Ordinal);
    }
}
