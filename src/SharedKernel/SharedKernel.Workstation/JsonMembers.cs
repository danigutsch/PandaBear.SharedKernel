using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>Puts the members of one JSON object into another one.</summary>
internal static class JsonMembers
{
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    /// <summary>
    /// Returns the installed object with each member of the source set to its value, and with its other members. A member that is an object
    /// is replaced as a whole. The installed bytes return unchanged when every member already has its value.
    /// </summary>
    /// <param name="installed">The object, or <see langword="null"/> when the file does not exist.</param>
    /// <param name="source">The object with the declared members.</param>
    /// <exception cref="InvalidOperationException">A text is not a JSON object with distinct members. The message quotes neither.</exception>
    public static ReadOnlyMemory<byte> Merge(ReadOnlyMemory<byte>? installed, ReadOnlyMemory<byte> source)
    {
        var declared = Object(source, "The source");
        var settings = installed is { } present ? Object(present, "The installed file") : [];
        var isChanged = false;
        foreach (var (name, value) in declared)
        {
            if (!settings.TryGetPropertyValue(name, out var active) || !JsonNode.DeepEquals(active, value))
            {
                settings[name] = value?.DeepClone();
                isChanged = true;
            }
        }

        if (!isChanged && installed is { } current)
        {
            return current;
        }

        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            settings.WriteTo(writer);
        }

        buffer.Write("\n"u8);
        return buffer.WrittenMemory;
    }

    private static JsonObject Object(ReadOnlyMemory<byte> json, string name)
    {
        try
        {
            if (JsonNode.Parse(json.Span, documentOptions: Strict) is JsonObject settings)
            {
                return settings;
            }
        }
        catch (JsonException)
        {
            // WHY: The message of the parser can quote the file, which can hold a secret.
        }

        throw new InvalidOperationException($"{name} is not a JSON object with distinct member names. It was not changed.");
    }
}
