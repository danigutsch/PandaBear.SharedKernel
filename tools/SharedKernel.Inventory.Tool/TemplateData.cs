using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The plain values that a roster or a template is made of: <see langword="null"/>, <see cref="bool"/>, <see cref="long"/>, <see cref="string"/>, a list or a
/// dictionary. A plain scalar that spells <c>true</c>, <c>false</c> or a whole number is typed; a quoted scalar stays text.
/// </summary>
internal static class TemplateData
{
    /// <summary>Converts a parsed value.</summary>
    /// <exception cref="FormatException">The value is a tagged node or an unresolved alias.</exception>
    internal static object? From(YamlValue node)
    {
        if (node.Tag is not null || node.Kind == YamlValueKind.Alias)
        {
            throw new FormatException("A roster or template value cannot be tagged or an alias.");
        }

        return node.Kind switch
        {
            YamlValueKind.Sequence => node.Items.Select(From).ToList(),
            YamlValueKind.Mapping => Mapping(node),
            _ => Scalar(node),
        };
    }

    /// <summary>Spells a value as text for an interpolation.</summary>
    /// <exception cref="FormatException">The value is missing, a list or a mapping.</exception>
    internal static string Text(object? value)
        => value switch
        {
            string text => text,
            bool flag => flag ? "true" : "false",
            long number => number.ToString(CultureInfo.InvariantCulture),
            PlainNumber plain => plain.Text,
            _ => throw new FormatException("Only text, flags and numbers can be written into text."),
        };

    /// <summary>Compares a value with an expected one: a list holds the expected value when one of its items is equal to it.</summary>
    internal static bool Equal(object? value, object? expected)
        => value is List<object?> list && expected is not List<object?> ? list.Any(item => Equal(item, expected))
            : value is null || expected is null ? value is null && expected is null
            : value is string or bool or long or PlainNumber && expected is string or bool or long or PlainNumber && Text(value) == Text(expected);

    /// <summary>Writes a value as flow-style YAML, which is JSON, on one line.</summary>
    internal static void Write(StringBuilder builder, object? value)
    {
        switch (value)
        {
            case null:
                builder.Append("null");
                break;
            case bool or long or PlainNumber:
                builder.Append(Text(value));
                break;
            case string text:
                builder.Append('"').Append(JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString()).Append('"');
                break;
            case List<object?> list:
                WriteList(builder, list);
                break;
            default:
                WriteMapping(builder, (Dictionary<string, object?>)value);
                break;
        }
    }

    private static void WriteList(StringBuilder builder, List<object?> list)
    {
        builder.Append('[');
        for (var index = 0; index < list.Count; index++)
        {
            builder.Append(index == 0 ? "" : ", ");
            Write(builder, list[index]);
        }

        builder.Append(']');
    }

    private static void WriteMapping(StringBuilder builder, Dictionary<string, object?> mapping)
    {
        builder.Append('{');
        var first = true;
        foreach (var (key, item) in mapping)
        {
            builder.Append(first ? "" : ", ");
            first = false;
            Write(builder, key);
            builder.Append(": ");
            Write(builder, item);
        }

        builder.Append('}');
    }

    private static Dictionary<string, object?> Mapping(YamlValue node)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            if (key.Kind != YamlValueKind.Scalar || !result.TryAdd(key.Text, From(value)))
            {
                throw new FormatException("A roster or template mapping needs unique text keys.");
            }
        }

        return result;
    }

    private static object? Scalar(YamlValue node)
    {
        if (!node.IsPlain)
        {
            return node.Text;
        }

        return node.Text switch
        {
            "true" => true,
            "false" => false,
            "" or "~" or "null" or "Null" or "NULL" => null,
            _ when long.TryParse(node.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number.ToString(CultureInfo.InvariantCulture) == node.Text => number,
            _ when IsDecimal(node.Text) => new PlainNumber(node.Text),
            _ => node.Text,
        };
    }

    /// <summary>Tells whether a plain scalar is a decimal or exponent number, which is written back as it was spelled so that a coordinate stays a number.</summary>
    private static bool IsDecimal(string text)
        => text.Length <= 32 && text.All(static c => char.IsAsciiDigit(c) || c is '+' or '-' or '.' or 'e' or 'E') && text.Any(char.IsAsciiDigit)
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number);
}
