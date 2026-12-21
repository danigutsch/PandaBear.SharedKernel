using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using SharedKernel.SecretScanning;

namespace SharedKernel.AI.Agents;

/// <summary>Prepares text for the record of a session.</summary>
internal static partial class SessionText
{
    private const int Start = 10_000;
    private const int End = 10_000;

    // Letters and signs stay readable, also for the scanner. The record is not HTML.
    private static readonly JsonSerializerOptions Json = new(AIJsonUtilities.DefaultOptions) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false };

    // The other rules are made for notes, and would remove the value of every variable that is called password.
    private static readonly SecretScanContext Context = new() { CatalogRulesOnly = true };

    /// <summary>Removes secrets, and shortens text that is too long.</summary>
    internal static string Clean(string text)
    {
        var clean = WithoutSecrets(text);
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

    private static string WithoutSecrets(string text)
    {
        var clean = Remove(text, PrivateKeys.Find(text).Select(static key => (key.Start, key.End, "private-key")));
        var secrets = SecretScanner.Default.Scan(clean, "session", Context).Concat(
            clean.Contains('\\', StringComparison.Ordinal) ? SecretScanner.Default.Scan(WithoutEscapes(clean), "session", Context) : []);
        return Remove(clean, secrets.Select(static secret => (secret.Location.Start, secret.Location.End, secret.RuleId)).OrderBy(static secret => secret.Start));
    }

    private static string Remove(string text, IEnumerable<(int Start, int End, string Rule)> parts)
    {
        var rest = new StringBuilder();
        var position = 0;
        foreach (var (start, end, rule) in parts.Where(static part => part.End > part.Start))
        {
            if (end > position)
            {
                rest.Append(text, position, Math.Max(start - position, 0)).Append(CultureInfo.InvariantCulture, $"[removed: {rule}]");
                position = end;
            }
        }

        return rest.Append(text, position, text.Length - position).ToString();
    }

    // In JSON, the n of a line break stands directly before a secret, which then looks like a part of a longer word. The length stays the same.
    private static string WithoutEscapes(string text) =>
        Escape().Replace(text, static match => match.Value[^1] == '"' ? new string(' ', match.Length - 1) + '"' : new string(' ', match.Length));

    [GeneratedRegex(@"\\+[nrt""]", RegexOptions.CultureInvariant)]
    private static partial Regex Escape();
}
