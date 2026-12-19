using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.AI;
using SharedKernel.SecretScanning;

namespace SharedKernel.AI.Agents;

/// <summary>Prepares text for the record of a session.</summary>
internal static class SessionText
{
    private const int Start = 10_000;
    private const int End = 10_000;

    // Letters and signs stay readable, also for the scanner. The record is not HTML.
    private static readonly JsonSerializerOptions Json = new(AIJsonUtilities.DefaultOptions) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false };

    /// <summary>Removes secrets, and shortens text that is too long.</summary>
    internal static string Clean(string text)
    {
        var clean = SecretRedaction.Remove(text);
        if (clean.Length <= Start + End)
        {
            return clean;
        }

        var (start, end) = (Boundary(clean, Start), clean.Length - End);
        end = char.IsLowSurrogate(clean[end]) ? end + 1 : end;
        return string.Create(CultureInfo.InvariantCulture, $"{clean.AsSpan(0, start)}\n({end - start} characters left out)\n{clean.AsSpan(end)}");
    }

    /// <summary>Returns where to cut a text, so that no character is cut in half.</summary>
    internal static int Boundary(string text, int length) => length < text.Length && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;

    /// <summary>Returns the arguments of a call as JSON.</summary>
    internal static string Arguments(IDictionary<string, object?>? arguments)
    {
        try
        {
            return JsonSerializer.Serialize(arguments ?? new Dictionary<string, object?>(), Json.GetTypeInfo<IDictionary<string, object?>>());
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            // A model can cut a character in half. The tool will refuse it, so the session goes on.
            return "(The arguments are not valid text.)";
        }
    }

    /// <summary>Returns the answer of a tool as text.</summary>
    internal static string Of(object? result) => result switch
    {
        JsonElement { ValueKind: JsonValueKind.String } text => text.GetString() ?? "",
        AIContent content => Of([content]),
        IEnumerable<AIContent> contents => Of(contents),
        null => "",
        _ => result.ToString() ?? "",
    };

    /// <summary>Names content that is no text.</summary>
    internal static string Name(AIContent content) => $"({content.GetType().Name} is not shown)";

    private static string Of(IEnumerable<AIContent> contents) => string.Join('\n', contents.Select(static content => content is TextContent text ? text.Text : Name(content)));
}
