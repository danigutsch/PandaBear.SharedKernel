using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes a JSON tree as block YAML, so that a test can build a declaration as data and change one value at a time.</summary>
internal static class YamlWriter
{
    /// <summary>Returns the document for an object.</summary>
    /// <param name="root">The tree to write.</param>
    internal static string Write(JsonObject root)
    {
        var text = new StringBuilder();
        Append(text, root, 0);
        return text.ToString();
    }

    private static void Append(StringBuilder text, JsonNode? node, int depth)
    {
        var pad = new string(' ', depth * 2);
        switch (node)
        {
            case JsonObject { Count: > 0 } owner:
                foreach (var (name, value) in owner)
                {
                    if (value is JsonObject { Count: > 0 } or JsonArray { Count: > 0 })
                    {
                        text.Append(pad).Append(Key(name)).Append(":\n");
                        Append(text, value, depth + 1);
                    }
                    else
                    {
                        text.Append(pad).Append(Key(name)).Append(": ").Append(Scalar(value)).Append('\n');
                    }
                }

                break;
            case JsonArray { Count: > 0 } items:
                foreach (var item in items)
                {
                    text.Append(pad).Append("- ").Append(Scalar(item)).Append('\n');
                }

                break;
        }
    }

    private static string Key(string name) => name.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-') ? name : "\"" + name + "\"";

    private static string Scalar(JsonNode? node) => node switch
    {
        null => "null",
        JsonObject => "{}",
        JsonArray => "[]",
        _ => node.ToJsonString()
    };
}
