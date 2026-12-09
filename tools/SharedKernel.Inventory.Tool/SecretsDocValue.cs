using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the fields of a registry entry: dotted lookup, the truth of a value and its text.</summary>
internal static class SecretsDocValue
{
    private static readonly string[] FalseBooleans = ["false", "False", "FALSE", "no", "No", "NO", "off", "Off", "OFF"];
    private static readonly string[] FalseWords = ["false", "False", "FALSE", "no", "No", "NO", "off", "Off", "OFF", "null", "Null", "NULL", "~", "0", ""];

    /// <summary>Follows a dotted path through nested mappings.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="path">The dotted path.</param>
    /// <returns>The value, or <see langword="null"/> when any step is missing or is not a mapping.</returns>
    internal static YamlValue? Find(YamlValue entry, string path)
    {
        var current = entry;
        foreach (var name in path.Split('.'))
        {
            var next = current.Kind == YamlValueKind.Mapping ? current.Entries.FirstOrDefault(pair => pair.Key.Text == name).Value : null;
            if (next is null)
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    /// <summary>Gets whether a value is present and is not empty, false, null or zero.</summary>
    internal static bool IsTruthy(YamlValue? value) => value switch
    {
        null => false,
        { Kind: YamlValueKind.Scalar } scalar => scalar.Text.Length > 0 && !(scalar.IsPlain && FalseWords.Contains(scalar.Text, StringComparer.Ordinal)),
        { Kind: YamlValueKind.Sequence } sequence => sequence.Items.Count > 0,
        _ => value.Entries.Count > 0
    };

    /// <summary>Gets whether a value is an explicit false.</summary>
    internal static bool IsFalse(YamlValue? value) => value is { Kind: YamlValueKind.Scalar, IsPlain: true } && FalseBooleans.Contains(value.Text, StringComparer.Ordinal);

    /// <summary>Gets the text of a scalar, or an empty string for a missing or null value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="what">Names the field for the error.</param>
    /// <exception cref="FormatException">The value is a list or a mapping, which has no single text.</exception>
    internal static string Text(YamlValue? value, string what)
        => value is null || (value.IsPlain && value.Text is "null" or "Null" or "NULL" or "~") ? string.Empty
            : value.Kind == YamlValueKind.Scalar ? value.Text : throw new FormatException($"{what} is not a single value.");
}
