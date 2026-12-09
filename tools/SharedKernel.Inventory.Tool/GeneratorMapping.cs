using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads mappings of generator declarations and of the catalog files they name, and reports what is wrong with a field by name, never by value.</summary>
internal static class GeneratorMapping
{
    /// <summary>Reads a mapping that has exactly the known fields.</summary>
    /// <param name="node">The mapping.</param>
    /// <param name="what">What the mapping is, for the diagnostic.</param>
    /// <param name="required">The fields that must be present.</param>
    /// <param name="optional">The fields that may be present.</param>
    /// <exception cref="FormatException">The node is not a plain mapping, a field repeats, is unknown or is missing.</exception>
    internal static Dictionary<string, YamlValue> Read(YamlValue node, string what, string[] required, string[] optional)
    {
        if (node.Kind != YamlValueKind.Mapping || node.Tag is not null || node.Anchor is not null)
        {
            throw new FormatException($"{what} must be a mapping.");
        }

        var result = new Dictionary<string, YamlValue>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            if (key.Kind != YamlValueKind.Scalar || key.Tag is not null)
            {
                throw new FormatException($"{what} has a key that is not plain text.");
            }

            if (!required.Contains(key.Text) && !optional.Contains(key.Text))
            {
                throw new FormatException($"{what} has the unknown field '{Safe(key.Text)}'.");
            }

            if (!result.TryAdd(key.Text, value))
            {
                throw new FormatException($"{what} repeats the field '{key.Text}'.");
            }
        }

        foreach (var name in required.Where(name => !result.ContainsKey(name)))
        {
            throw new FormatException($"{what} lacks the field '{name}'.");
        }

        return result;
    }

    /// <summary>Finds one top-level field of a file that this tool does not own, ignoring the fields it does not read.</summary>
    /// <param name="node">The root of the file.</param>
    /// <param name="key">The field name.</param>
    /// <returns>The value, or <see langword="null"/> when the field is absent.</returns>
    /// <exception cref="FormatException">The root is not a mapping or repeats the field.</exception>
    internal static YamlValue? Find(YamlValue node, string key)
    {
        if (node.Kind != YamlValueKind.Mapping)
        {
            throw new FormatException("A referenced file must hold a mapping.");
        }

        var matches = node.Entries.Where(entry => entry.Key.Kind == YamlValueKind.Scalar && entry.Key.Text == key).Select(entry => entry.Value).ToArray();
        return matches.Length switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new FormatException($"A referenced file repeats the field '{key}'.")
        };
    }

    /// <summary>Reads a sequence.</summary>
    /// <exception cref="FormatException">The node is not an untagged sequence.</exception>
    internal static IReadOnlyList<YamlValue> List(YamlValue node, string what)
        => node.Kind == YamlValueKind.Sequence && node.Tag is null ? node.Items : throw new FormatException($"{what} must be a list.");

    private static string Safe(string text) => text.Length <= 40 && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ? text : "(unprintable)";
}
