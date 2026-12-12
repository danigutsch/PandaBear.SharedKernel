using System.Globalization;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Custody;

/// <summary>Reads exact, untagged site declaration mappings and nonempty scalar fields.</summary>
public static class SiteDeclarationFields
{
    /// <exception cref="FormatException">The mapping is tagged, incomplete, duplicated or contains an unknown name.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public static Dictionary<string, YamlValue> Fields(YamlValue node, params ReadOnlySpan<string> keys) => Fields(node, keys, []);

    /// <exception cref="FormatException">The mapping is tagged, lacks a required name, duplicates a name or contains an unknown name.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public static Dictionary<string, YamlValue> Fields(YamlValue node, ReadOnlySpan<string> required, ReadOnlySpan<string> optional)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind != YamlValueKind.Mapping || node.Tag is not null || node.Anchor is not null || node.Entries.Count < required.Length
            || node.Entries.Count > required.Length + optional.Length)
        {
            throw Invalid();
        }

        var result = new Dictionary<string, YamlValue>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            var name = Text(key);
            if (!(required.Contains(name) || optional.Contains(name)) || !result.TryAdd(name, value))
            {
                throw Invalid();
            }
        }

        foreach (var name in required)
        {
            if (!result.ContainsKey(name))
            {
                throw Invalid();
            }
        }

        return result;
    }

    /// <exception cref="FormatException">The value is not an untagged sequence.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<YamlValue> Items(YamlValue node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind == YamlValueKind.Sequence && node.Tag is null && node.Anchor is null ? node.Items : throw Invalid();
    }

    /// <exception cref="FormatException">The value is not a plain <c>true</c> or <c>false</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static bool Flag(YamlValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.IsPlain && Text(value) is "true" or "false" ? Text(value) == "true" : throw Invalid();
    }

    /// <exception cref="FormatException">The value is not a plain whole number from zero to <paramref name="maximum"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static int Count(YamlValue value, int maximum)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.IsPlain && int.TryParse(Text(value), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number <= maximum ? number : throw Invalid();
    }

    /// <exception cref="FormatException">A declaration field must contain a usable scalar value.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static string Text(YamlValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Kind == YamlValueKind.Scalar && value.Tag is null && value.Anchor is null && !string.IsNullOrWhiteSpace(value.Text)
            && !value.Text.Any(char.IsControl) && !(value.IsPlain && value.Text is "~" or "null" or "Null" or "NULL") ? value.Text : throw Invalid();
    }

    private static FormatException Invalid() => new("Invalid site declaration field.");
}
