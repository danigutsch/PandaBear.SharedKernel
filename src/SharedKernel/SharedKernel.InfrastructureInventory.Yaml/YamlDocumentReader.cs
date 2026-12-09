using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Projects ordinary mappings, sequences and scalar text into the inventory schema.</summary>
internal static class YamlDocumentReader
{
    /// <summary>Reads untyped inventory data with the selected null policy.</summary>
    /// <exception cref="FormatException">The document has an unsupported value or an ambiguous key.</exception>
    internal static JsonNode Read(string yaml, bool allowNullValues = false) =>
        Project(YamlDocument.Read(yaml), allowNullValues) ?? throw new FormatException("The document must have a root value.");

    private static JsonNode? Project(YamlValue node, bool allowNullValues)
    {
        if (node.Tag is not null || node.Anchor is not null)
        {
            throw new FormatException("Inventory values cannot have anchors or tags.");
        }

        return node.Kind switch
        {
            YamlValueKind.Scalar => JsonValue.Create(Text(node, allowNullValues)),
            YamlValueKind.Sequence => new JsonArray([.. node.Items.Select(item => Project(item, allowNullValues))]),
            YamlValueKind.Mapping => Mapping(node, allowNullValues),
            _ => throw new FormatException("Inventory aliases are unsupported.")
        };
    }

    private static JsonObject Mapping(YamlValue node, bool allowNullValues)
    {
        var mapping = new JsonObject();
        foreach (var (keyNode, value) in node.Entries)
        {
            var key = Text(keyNode, false);
            if (string.IsNullOrWhiteSpace(key) || key == "<<" || mapping.ContainsKey(key))
            {
                throw new FormatException("Inventory mapping keys must be unique, nonempty names. Merge keys are unsupported.");
            }

            mapping.Add(key, Project(value, allowNullValues));
        }

        return mapping;
    }

    private static string? Text(YamlValue node, bool allowNullValues)
    {
        if (node.Kind != YamlValueKind.Scalar || node.Tag is not null || node.Anchor is not null)
        {
            throw new FormatException("Expected an inventory scalar.");
        }

        if (node.IsPlain && node.Text is "" or "~" or "null" or "Null" or "NULL")
        {
            return allowNullValues ? null : throw new FormatException("Inventory values cannot be null.");
        }

        return node.Text;
    }
}
