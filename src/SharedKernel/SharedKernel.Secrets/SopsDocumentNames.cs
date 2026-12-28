using System.Text.Json;

namespace SharedKernel.Secrets;

/// <summary>Reads the top-level names of a SOPS document, which SOPS leaves in clear. It reads no value and decrypts nothing.</summary>
internal static class SopsDocumentNames
{
    private const string MetadataName = "sops";

    /// <summary>
    /// Returns the top-level names other than <c>sops</c> in document order, or <see langword="null"/> when the text is not a document with one
    /// <c>sops</c> block in the subset that SOPS writes.
    /// </summary>
    public static IReadOnlyList<string>? TopLevel(string content, SopsFormat format) =>
        format == SopsFormat.Json ? Json(content) : Yaml(content);

    private static List<string>? Json(string content)
    {
        try
        {
            using var document = JsonDocument.Parse(content, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(MetadataName, out var metadata) || metadata.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return [.. root.EnumerateObject().Select(static property => property.Name).Where(static name => name != MetadataName)];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<string>? Yaml(string content)
    {
        if (SopsYamlSubset.HasTag(content) || SopsYamlSubset.Read(content) is not { } document)
        {
            return null;
        }

        List<string> names = [];
        foreach (var line in document.DataLines)
        {
            if (line.Length == 0 || line[0] is ' ' or '#')
            {
                continue;
            }

            // WHY: SopsYamlSubset.Read accepted every line at column zero as a mapping key, so the colon exists.
            names.Add(line[..SopsYamlSubset.FindMappingColon(line)].Trim(' ', '"', '\''));
        }

        return names;
    }
}
