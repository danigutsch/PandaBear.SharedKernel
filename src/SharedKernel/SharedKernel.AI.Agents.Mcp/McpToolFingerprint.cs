using System.Security.Cryptography;
using System.Text.Json;

namespace SharedKernel.AI.Agents.Mcp;

/// <summary>Computes what a tool of a server looks like to a model, as one short value. A server can change a tool at any time, and the value shows it.</summary>
public static class McpToolFingerprint
{
    /// <summary>Computes the value from everything of a tool that a model reads.</summary>
    /// <param name="name">The name that the server gave the tool.</param>
    /// <param name="description">The description.</param>
    /// <param name="schema">The schema of the arguments. The order of its properties and its white space do not count.</param>
    /// <returns>The SHA-256 hash in lower-case hexadecimal digits.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static string Of(string name, string description, JsonElement schema)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(description);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            writer.WriteStringValue(name);
            writer.WriteStringValue(description);
            Write(writer, schema);
            writer.WriteEndArray();
        }

        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    private static void Write(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(static property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    Write(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    Write(writer, item);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.Undefined:
                writer.WriteNullValue();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }
}
