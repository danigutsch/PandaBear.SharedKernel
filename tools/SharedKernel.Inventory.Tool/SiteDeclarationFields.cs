using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads exact, untagged site declaration mappings and nonempty scalar fields.</summary>
internal static class SiteDeclarationFields
{
    /// <exception cref="FormatException">The mapping is tagged, incomplete, duplicated or contains an unknown name.</exception>
    internal static Dictionary<string, YamlValue> Fields(YamlValue node, params ReadOnlySpan<string> keys)
    {
        if (node.Kind != YamlValueKind.Mapping || node.Tag is not null || node.Anchor is not null || node.Entries.Count != keys.Length)
        {
            throw Invalid();
        }

        var result = new Dictionary<string, YamlValue>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            var name = Text(key);
            if (!keys.Contains(name) || !result.TryAdd(name, value))
            {
                throw Invalid();
            }
        }

        return result;
    }

    /// <exception cref="FormatException">A declaration field must contain a usable scalar value.</exception>
    internal static string Text(YamlValue value)
        => value.Kind == YamlValueKind.Scalar && value.Tag is null && value.Anchor is null && !string.IsNullOrWhiteSpace(value.Text)
            && !value.Text.Any(char.IsControl) && !(value.IsPlain && value.Text is "~" or "null" or "Null" or "NULL") ? value.Text : throw Invalid();

    private static FormatException Invalid() => new("Invalid site declaration field.");
}
