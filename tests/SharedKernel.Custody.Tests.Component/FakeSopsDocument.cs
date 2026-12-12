using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Custody.Tests.Component;

/// <summary>
/// The plaintext tree that the fake sops keeps: a plain scalar that spells <c>true</c>, <c>false</c>, a null or a number is typed, a quoted one stays
/// text, and the tree is written back as one-line flow YAML.
/// </summary>
internal static class FakeSopsDocument
{
    /// <summary>Converts a parsed document.</summary>
    internal static JsonNode? From(YamlValue node) => node.Kind switch
    {
        YamlValueKind.Sequence => new JsonArray([.. node.Items.Select(From)]),
        YamlValueKind.Mapping => Mapping(node),
        _ => Scalar(node),
    };

    /// <summary>Returns the text of a node that is a string, or <see langword="null"/>.</summary>
    internal static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>Writes a node as flow-style YAML on one line.</summary>
    internal static void Write(StringBuilder builder, JsonNode? node)
    {
        switch (node)
        {
            case null:
                builder.Append("null");
                break;
            case JsonArray list:
                builder.Append('[').AppendJoin(", ", list.Select(item => Written(item))).Append(']');
                break;
            case JsonObject mapping:
                builder.Append('{').AppendJoin(", ", mapping.Select(entry => Quoted(entry.Key) + ": " + Written(entry.Value))).Append('}');
                break;
            default:
                builder.Append(Text(node) is { } text ? Quoted(text) : node.ToJsonString());
                break;
        }
    }

    private static string Written(JsonNode? node)
    {
        var builder = new StringBuilder();
        Write(builder, node);
        return builder.ToString();
    }

    private static string Quoted(string text) => '"' + JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString() + '"';

    private static JsonObject Mapping(YamlValue node)
    {
        var result = new JsonObject();
        foreach (var (key, value) in node.Entries)
        {
            result[key.Text] = From(value);
        }

        return result;
    }

    private static JsonNode? Scalar(YamlValue node)
    {
        if (!node.IsPlain)
        {
            return JsonValue.Create(node.Text);
        }

        return node.Text switch
        {
            "true" => JsonValue.Create(true),
            "false" => JsonValue.Create(false),
            "" or "~" or "null" or "Null" or "NULL" => null,
            _ when double.TryParse(node.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
                && node.Text.All(static c => char.IsAsciiDigit(c) || c is '-' or '.' or 'e' or 'E') => JsonNode.Parse(node.Text),
            _ => JsonValue.Create(node.Text),
        };
    }
}
