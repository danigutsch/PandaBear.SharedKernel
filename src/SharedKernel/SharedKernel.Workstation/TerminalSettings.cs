using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>
/// Puts declared settings into the settings of Windows Terminal, which are JSON with comments and trailing commas. A member that is not
/// declared, an entry of a list that is not declared, and every comment outside a replaced value stay.
/// </summary>
internal static class TerminalSettings
{
    private const string Profiles = "profiles";
    private const string Defaults = "defaults";
    private const string List = "list";

    private static readonly JsonDocumentOptions Options = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        AllowDuplicateProperties = false,
    };

    /// <summary>Returns the installed settings with the declared ones. The installed bytes return unchanged when they are right.</summary>
    /// <param name="installed">The settings, or <see langword="null"/> when the file does not exist.</param>
    /// <param name="source">The declared settings.</param>
    /// <exception cref="InvalidOperationException">A text has not the shape of settings. The message quotes neither.</exception>
    public static ReadOnlyMemory<byte> Merge(ReadOnlyMemory<byte>? installed, ReadOnlyMemory<byte> source)
    {
        var declared = Object(source, "The source");
        if (installed is not { } present)
        {
            JsonObject created = [];
            Merge(created, declared);
            return Indented(created);
        }

        var text = present[(present.Span.StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0)..];
        var current = Object(text, "The installed file");
        var merged = (JsonObject)current.DeepClone();
        Merge(merged, declared);
        return JsonNode.DeepEquals(current, merged)
            ? present
            : (byte[])[.. present.Span[..(present.Length - text.Length)], .. Verified(new CommentedJson(text).Rewrite(current, merged), merged)];
    }

    /// <summary>Returns a rewritten text only when it holds exactly the merged settings, so an error of the rewrite never reaches the file.</summary>
    /// <exception cref="InvalidOperationException">The text holds something else.</exception>
    internal static byte[] Verified(byte[] rewritten, JsonObject merged) =>
        JsonNode.DeepEquals(Object(rewritten, "The result"), merged) ? rewritten : throw Unsupported("The result does not hold the declared settings.");

    private static void Merge(JsonObject settings, JsonObject declared)
    {
        foreach (var (name, value) in declared)
        {
            if (name == Profiles)
            {
                MergeProfiles(settings, value as JsonObject ?? throw Unsupported($"{Profiles} must be an object in the source."));
            }
            else if (TerminalEntries.IsKnown(name))
            {
                TerminalEntries.Merge(Array(settings, name), value, name);
            }
            else
            {
                settings[name] = value?.DeepClone();
            }
        }
    }

    private static void MergeProfiles(JsonObject settings, JsonObject declared)
    {
        if (settings[Profiles] is JsonArray older)
        {
            // WHY: Windows Terminal also accepts the list of the profiles without an object around it.
            settings[Profiles] = new JsonObject { [List] = older.DeepClone() };
        }

        var profiles = (settings[Profiles] ??= new JsonObject()) as JsonObject ?? throw Unsupported($"{Profiles} must be an object or an array.");
        foreach (var (name, value) in declared)
        {
            switch (name, value)
            {
                case (List, _):
                    TerminalEntries.Merge(Array(profiles, List), value, Profiles);
                    break;
                case (Defaults, JsonObject defaults):
                    TerminalEntries.MergeObject((profiles[Defaults] ??= new JsonObject()) as JsonObject ?? throw Unsupported($"{Defaults} must be an object."), defaults);
                    break;
                default:
                    throw Unsupported($"{Profiles} can only have the object {Defaults} and the array {List} in the source.");
            }
        }
    }

    private static JsonArray Array(JsonObject parent, string name) =>
        (parent[name] ??= new JsonArray()) as JsonArray ?? throw Unsupported($"{name} must be an array.");

    private static InvalidOperationException Unsupported(string problem) => new($"The settings of Windows Terminal were not changed: {problem}");

    private static JsonObject Object(ReadOnlyMemory<byte> json, string name)
    {
        try
        {
            if (JsonNode.Parse(json.Span, documentOptions: Options) is JsonObject settings)
            {
                return settings;
            }
        }
        catch (JsonException)
        {
            // WHY: The message of the parser can quote the file.
        }

        throw Unsupported($"{name} is not a JSON object with distinct member names.");
    }

    private static ReadOnlyMemory<byte> Indented(JsonObject settings)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            settings.WriteTo(writer);
        }

        buffer.Write("\n"u8);
        return buffer.WrittenMemory;
    }
}
