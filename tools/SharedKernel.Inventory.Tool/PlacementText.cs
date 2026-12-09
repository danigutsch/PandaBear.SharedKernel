using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Writes values the way a refusal quotes them, so that a diagnostic shows what was declared without echoing a structure.</summary>
internal static class PlacementText
{
    private static readonly string[] NullWords = ["", "~", "null", "Null", "NULL"];

    /// <summary>Returns whether a value is an empty or null plain scalar, which a row treats as stating nothing.</summary>
    /// <param name="value">The value.</param>
    internal static bool IsNull(YamlValue value)
        => value.IsPlain && NullWords.Contains(value.Text);

    /// <summary>Describes a declared value in a refusal.</summary>
    /// <param name="value">The value.</param>
    internal static string Describe(YamlValue value) => value.Kind switch
    {
        YamlValueKind.Sequence => "a list",
        YamlValueKind.Mapping => "a mapping",
        YamlValueKind.Alias => "an alias",
        _ when IsNull(value) => "null",
        _ when value.IsPlain => Clean(value.Text),
        _ => "'" + Clean(value.Text) + "'",
    };

    /// <summary>Quotes each word and lists them in brackets.</summary>
    /// <param name="words">The words, already in the order to show.</param>
    internal static string List(IEnumerable<string> words) => "[" + string.Join(", ", words.Select(static word => "'" + word + "'")) + "]";

    /// <summary>Shortens a text to 64 characters and replaces control characters, so that a diagnostic cannot carry a terminal sequence.</summary>
    /// <param name="text">The text.</param>
    internal static string Clean(string text)
        => new([.. text.Take(64).Select(static c => char.IsControl(c) ? '?' : c)]);
}
