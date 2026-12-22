using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Converts an untagged YAML value into the JSON that the appliance's settings store takes, resolving plain scalars by the YAML core schema.</summary>
internal static partial class HomeAssistantYamlJson
{
    private static readonly string[] NullSpellings = ["", "~", "null", "Null", "NULL"];

    /// <summary>Converts the value and every nested value.</summary>
    /// <exception cref="FormatException">The value carries a tag, an anchor or an alias, or a mapping key is not text.</exception>
    public static JsonNode? Convert(YamlValue value)
    {
        if (value.Tag is not null || value.Anchor is not null || value.Kind == YamlValueKind.Alias)
        {
            throw new FormatException("Tags, anchors and aliases are not accepted in Home Assistant settings.");
        }

        return value.Kind switch
        {
            YamlValueKind.Sequence => new JsonArray([.. value.Items.Select(Convert)]),
            YamlValueKind.Mapping => Mapping(value),
            _ => Scalar(value)
        };
    }

    private static JsonObject Mapping(YamlValue value)
    {
        var result = new JsonObject();
        foreach (var (key, item) in value.Entries)
        {
            if (key.Kind != YamlValueKind.Scalar || !result.TryAdd(key.Text, Convert(item)))
            {
                throw new FormatException("A Home Assistant settings mapping needs unique text keys.");
            }
        }

        return result;
    }

    private static JsonNode? Scalar(YamlValue value)
    {
        if (!value.IsPlain)
        {
            return value.Text;
        }

        if (NullSpellings.Contains(value.Text, StringComparer.Ordinal))
        {
            return null;
        }

        if (value.Text is "true" or "True" or "TRUE")
        {
            return true;
        }

        if (value.Text is "false" or "False" or "FALSE")
        {
            return false;
        }

        if (WholeNumber().IsMatch(value.Text))
        {
            // WHY: A whole number that no 64-bit integer holds stays text; a float would silently lose digits.
            return long.TryParse(value.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole) ? whole : value.Text;
        }

        if (!Real().IsMatch(value.Text))
        {
            return value.Text;
        }

        // WHY: The pattern admits only text that parses; an exponent beyond the double range reads as infinity and stays text.
        var real = double.Parse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture);
        return double.IsFinite(real) ? real : value.Text;
    }

    [GeneratedRegex(@"\A[-+]?[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex WholeNumber();

    [GeneratedRegex(@"\A[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Real();
}
