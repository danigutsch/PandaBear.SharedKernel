using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads declarations and observations into JSON nodes, and answers the questions that the policy checks ask of untyped data.</summary>
internal static class PolicyNodes
{
    /// <summary>Reads a YAML document, resolving anchors and aliases; plain scalars become booleans, whole numbers or null, and everything else stays text.</summary>
    /// <exception cref="FormatException">The document is oversized, tagged, has a merge key or a duplicate key, or is outside the supported syntax.</exception>
    internal static JsonNode? FromYaml(string text) => Convert(YamlDocument.ResolveAliases(YamlDocument.Read(text)));

    /// <summary>Reads a JSON document whose objects have unique property names.</summary>
    /// <exception cref="FormatException">The bytes are not such a document.</exception>
    internal static JsonNode? FromJson(byte[] bytes)
    {
        try
        {
            return JsonNode.Parse(bytes, null, new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new FormatException("The file is not JSON with unique property names.", exception);
        }
    }

    /// <summary>Returns the kind of a node, with <see langword="null"/> as <see cref="JsonValueKind.Null"/>.</summary>
    internal static JsonValueKind Kind(JsonNode? node) => node?.GetValueKind() ?? JsonValueKind.Null;

    /// <summary>Returns the text of a string node, or <see langword="null"/> for anything else.</summary>
    internal static string? Text(JsonNode? node) => Kind(node) == JsonValueKind.String ? node!.GetValue<string>() : null;

    /// <summary>Returns whether a node is text with something other than white space in it, which is what a stated reason or name is.</summary>
    internal static bool Stated(JsonNode? node) => Text(node) is { } text && text.Trim().Length > 0;

    /// <summary>Returns whether a value counts as set in a condition: false, null, zero and empty values do not.</summary>
    internal static bool Truthy(JsonNode? node) => Kind(node) switch
    {
        JsonValueKind.True => true,
        JsonValueKind.String => node!.GetValue<string>().Length > 0,
        JsonValueKind.Number => Number(node) != 0,
        JsonValueKind.Array => node!.AsArray().Count > 0,
        JsonValueKind.Object => node!.AsObject().Count > 0,
        _ => false
    };

    /// <summary>Returns the value of a number node, whether it was read from JSON or from YAML, or zero for anything else.</summary>
    internal static double Number(JsonNode? node)
        => Kind(node) == JsonValueKind.Number ? node!.AsValue().TryGetValue<double>(out var real) ? real : node.AsValue().TryGetValue<long>(out var whole) ? whole : 0 : 0;

    /// <summary>Returns the member of an object, or <see langword="null"/> when it is absent or null.</summary>
    internal static JsonNode? Get(JsonObject owner, string name) => owner.TryGetPropertyValue(name, out var value) ? value : null;

    /// <summary>Returns a node as text in its JSON spelling (<c>null</c>, <c>true</c>, <c>false</c>, a string unquoted), so that a number and its text compare as one value.</summary>
    internal static string ComparableText(JsonNode? node) => Kind(node) switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => "null",
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.String => node!.GetValue<string>(),
        _ => node!.ToJsonString()
    };

    /// <summary>Returns a short JSON rendering for a message, never longer than 60 characters.</summary>
    internal static string Brief(JsonNode? node)
    {
        var text = node?.ToJsonString() ?? "null";
        return text.Length <= 60 ? text : text[..57] + "...";
    }

    /// <summary>Requires an object.</summary>
    /// <exception cref="FormatException">The node is not an object.</exception>
    internal static JsonObject Object(JsonNode? node, string what) => node as JsonObject ?? throw new FormatException($"{what} must be a mapping.");

    /// <summary>Requires an array.</summary>
    /// <exception cref="FormatException">The node is not an array.</exception>
    internal static JsonArray Array(JsonNode? node, string what) => node as JsonArray ?? throw new FormatException($"{what} must be a list.");

    /// <summary>Requires non-blank text.</summary>
    /// <exception cref="FormatException">The node is not text with content.</exception>
    internal static string Required(JsonNode? node, string what) => Stated(node) ? Text(node)! : throw new FormatException($"{what} must be text.");

    /// <summary>Requires that an object holds every required name and no name outside the two lists.</summary>
    /// <exception cref="FormatException">A required name is missing or an unknown name is present.</exception>
    internal static void Exact(JsonObject owner, string what, string[] required, string[] optional)
    {
        foreach (var name in required.Where(name => !owner.ContainsKey(name)))
        {
            throw new FormatException($"{what} lacks '{name}'.");
        }

        foreach (var name in owner.Select(pair => pair.Key).Where(name => !required.Contains(name) && !optional.Contains(name)))
        {
            throw new FormatException($"{what} has the unknown name '{name}'.");
        }
    }

    private static JsonNode? Convert(YamlValue value)
    {
        if (value.Tag is not null)
        {
            throw new FormatException("YAML tags are not supported.");
        }

        return value.Kind switch
        {
            YamlValueKind.Mapping => Mapping(value),
            YamlValueKind.Sequence => new JsonArray(value.Items.Select(Convert).ToArray()),
            _ => Scalar(value)
        };
    }

    private static JsonObject Mapping(YamlValue value)
    {
        var result = new JsonObject();
        foreach (var (key, member) in value.Entries)
        {
            if (key.Kind != YamlValueKind.Scalar || key.Tag is not null || key.Text == "<<" || result.ContainsKey(key.Text))
            {
                throw new FormatException("A mapping key must be unique plain text, and merge keys are not supported.");
            }

            result.Add(key.Text, Convert(member));
        }

        return result;
    }

    private static JsonValue? Scalar(YamlValue value)
    {
        if (!value.IsPlain)
        {
            return JsonValue.Create(value.Text);
        }

        return value.Text switch
        {
            "" or "~" or "null" or "Null" or "NULL" => null,
            "true" or "True" or "TRUE" => JsonValue.Create(true),
            "false" or "False" or "FALSE" => JsonValue.Create(false),
            var text when text.Length <= 15 && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) => JsonValue.Create(number),
            var text => JsonValue.Create(text)
        };
    }
}
