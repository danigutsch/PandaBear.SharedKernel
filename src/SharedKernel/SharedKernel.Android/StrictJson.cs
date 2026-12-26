using System.Buffers;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Android;

/// <summary>Reads JSON that a phone, the network or a person wrote. A repeated member name is an error, and no message repeats a value.</summary>
internal static class StrictJson
{
    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false };

    /// <summary>Parses a JSON object.</summary>
    /// <param name="content">The UTF-8 text.</param>
    /// <param name="description">Names the text at the start of an error.</param>
    /// <exception cref="InvalidOperationException">The text is not one JSON object.</exception>
    public static JsonObject ParseObject(ReadOnlySpan<byte> content, string description) =>
        Parse(content, description) as JsonObject ?? throw new InvalidOperationException($"{description} must be a JSON object.");

    /// <summary>Parses JSON.</summary>
    /// <exception cref="InvalidOperationException">The text is not valid JSON.</exception>
    public static JsonNode? Parse(ReadOnlySpan<byte> content, string description)
    {
        try
        {
            return JsonNode.Parse(content, documentOptions: Options);
        }
        catch (JsonException exception)
        {
            throw Invalid(description, exception);
        }
    }

    /// <summary>Parses JSON text.</summary>
    /// <exception cref="InvalidOperationException">The text is not valid JSON.</exception>
    public static JsonNode? Parse(string content, string description)
    {
        try
        {
            return JsonNode.Parse(content, documentOptions: Options);
        }
        catch (JsonException exception)
        {
            throw Invalid(description, exception);
        }
    }

    /// <summary>Returns the text of a member, or <see langword="null"/> when it is absent, <see langword="null"/>, or not text.</summary>
    public static string? Text(JsonObject item, string name) => item[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>Returns the text of a member that must not be blank.</summary>
    /// <exception cref="InvalidOperationException">The member is absent, blank, or not text.</exception>
    public static string RequiredText(JsonObject item, string name, string description) =>
        Text(item, name) is { } text && !string.IsNullOrWhiteSpace(text) ? text : throw new InvalidOperationException($"{description}: {name} must be text.");

    /// <summary>Returns the number of a member, or <see langword="null"/> when it is absent or not a whole number.</summary>
    public static int? Number(JsonObject item, string name) => item[name] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;

    /// <summary>Returns the switch of a member, or <see langword="null"/> when it is absent or neither true nor false.</summary>
    public static bool? Switch(JsonObject item, string name) => item[name] is JsonValue value && value.TryGetValue<bool>(out var isSet) ? isSet : null;

    /// <summary>Writes indented JSON with one line break at the end.</summary>
    public static byte[] Write(Action<Utf8JsonWriter> write)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            write(writer);
        }

        byte[] content = [.. buffer.WrittenSpan, (byte)'\n'];

        // WHY: The buffer can hold the settings of an app, and clearing it overwrites them.
        buffer.Clear();
        return content;
    }

    private static InvalidOperationException Invalid(string description, JsonException exception) => new(
        string.Create(CultureInfo.InvariantCulture, $"{description} is not valid JSON at line {(exception.LineNumber ?? 0) + 1}, or repeats a member name."));
}
