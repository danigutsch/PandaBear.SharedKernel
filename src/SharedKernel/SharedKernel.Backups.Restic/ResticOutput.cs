using System.Text.Json;

namespace SharedKernel.Backups.Restic;

/// <summary>What the report takes from the JSON output of <c>restic backup</c>.</summary>
/// <param name="Snapshot">The snapshot of the summary.</param>
/// <param name="Errors">The number of errors and diagnostics.</param>
/// <param name="Kinds">The most frequent kinds of error.</param>
/// <param name="Paths">The first paths with an error.</param>
internal sealed record ResticOutput(string? Snapshot, int Errors, IReadOnlyList<BackupReportKind> Kinds, IReadOnlyList<string> Paths)
{
    private const int MaxKinds = 20;
    private const int MaxPaths = 50;
    private const int MaxMessageLength = 300;

    /// <summary>Gets the result of a run without output of restic.</summary>
    public static ResticOutput None { get; } = new(null, 0, [], []);

    /// <summary>Reads the standard output, which holds the summary, and the standard error, which holds one line for each error.</summary>
    public static async Task<ResticOutput> Read(Stream output, Stream error, CancellationToken cancellationToken)
    {
        string? snapshot = null;
        using (var reader = new StreamReader(output, leaveOpen: true))
        {
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                snapshot = Text(line, "summary", "snapshot_id") ?? snapshot;
            }
        }

        Dictionary<string, int> kinds = new(StringComparer.Ordinal);
        HashSet<string> paths = new(StringComparer.Ordinal);
        HashSet<(string, string)> seen = [];
        List<string> first = [];
        string? exit = null;
        var errors = 0;
        using (var reader = new StreamReader(error, leaveOpen: true))
        {
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                if (Text(line, "exit_error", "message") is { } summary)
                {
                    exit = summary;
                    continue;
                }

                var (message, path) = Parse(line);
                if (path is { Length: > 0 })
                {
                    if (!seen.Add((path, message)))
                    {
                        continue;
                    }

                    message = message.Replace(path, "<path>", StringComparison.Ordinal);
                    if (paths.Add(path) && first.Count < MaxPaths)
                    {
                        first.Add(path);
                    }
                }

                Count(message);
            }
        }

        // WHY: The line with which restic exits repeats the errors before it, and counts only when there is no other.
        if (errors == 0 && exit is not null)
        {
            Count(exit);
        }

        return new ResticOutput(
            snapshot,
            errors,
            [.. kinds.OrderByDescending(static kind => kind.Value).ThenBy(static kind => kind.Key, StringComparer.Ordinal).Take(MaxKinds).Select(static kind => new BackupReportKind(kind.Key, kind.Value))],
            first);

        void Count(string message)
        {
            errors++;
            message = message.Length > MaxMessageLength ? message[..MaxMessageLength] : message;
            kinds[message] = kinds.GetValueOrDefault(message) + 1;
        }
    }

    /// <summary>Returns the message and the path of a line of the error output. A line that is no error object is its own message.</summary>
    private static (string Message, string? Path) Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
            {
                var path = root.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                return (message.GetString()!, path);
            }

            return (line, null);
        }
        catch (JsonException)
        {
            return (line, null);
        }
    }

    private static string? Text(string line, string type, string property)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("message_type", out var kind) && kind.ValueKind == JsonValueKind.String && kind.ValueEquals(type)
                && root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
