using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>Reads the mutants of Stryker's <c>mutation-report.json</c> files and merges the reports of the shards of one config.</summary>
internal static class MutationReport
{
    // The reason that dotnet-stryker gives a mutant of a file that --mutate does not name.
    private const string OutsideRunReason = "Removed by mutate filter";

    /// <summary>A mutant of a report.</summary>
    /// <param name="File">The source file as the report names it, with <c>/</c> separators.</param>
    /// <param name="Mutator">The mutator name.</param>
    /// <param name="Original">The source text that the mutant replaces.</param>
    /// <param name="Replacement">The text that the mutant puts there.</param>
    /// <param name="Status">The Stryker status.</param>
    /// <param name="IsStatic">Whether the mutant sits in a static initializer.</param>
    /// <param name="IsOutsideRun">Whether the run left the mutant out because its file was not among the mutated ones.</param>
    internal sealed record Mutant(string File, string Mutator, string Original, string Replacement, string Status, bool IsStatic, bool IsOutsideRun);

    /// <summary>
    /// Returns each mutant once. Every shard report lists every mutant and marks the ones of other shards as outside its
    /// run, so the result of the shard that holds the mutant wins.
    /// </summary>
    /// <exception cref="JsonException">A report is not a mutation report.</exception>
    public static IReadOnlyCollection<Mutant> Merge(IEnumerable<string> reports)
    {
        var merged = new Dictionary<(string File, string Id), Mutant>();
        foreach (var report in reports)
        {
            using var document = JsonDocument.Parse(BoundedReader.ReadAllBytes(report, BoundedReader.ReportFileLimit));
            foreach (var file in document.RootElement.GetProperty("files").EnumerateObject())
            {
                var name = file.Name.Replace('\\', '/');
                var lines = file.Value.GetProperty("source").GetString()!.Split('\n');
                foreach (var mutant in file.Value.GetProperty("mutants").EnumerateArray())
                {
                    var key = (name, mutant.GetProperty("id").ToString());
                    if (!merged.TryGetValue(key, out var known) || known.IsOutsideRun)
                    {
                        merged[key] = Read(name, lines, mutant);
                    }
                }
            }
        }

        return merged.Values;
    }

    private static Mutant Read(string file, string[] lines, JsonElement mutant) =>
        new(
            file,
            mutant.GetProperty("mutatorName").GetString()!,
            Original(lines, mutant.GetProperty("location")),
            mutant.TryGetProperty("replacement", out var replacement) ? replacement.GetString() ?? string.Empty : string.Empty,
            mutant.GetProperty("status").GetString()!,
            mutant.TryGetProperty("static", out var isStatic) && isStatic.ValueKind == JsonValueKind.True,
            mutant.TryGetProperty("statusReason", out var reason) && reason.ValueKind == JsonValueKind.String && reason.GetString() == OutsideRunReason);

    // Lines and columns count from one, and the end column is the first one after the text.
    private static string Original(string[] lines, JsonElement location)
    {
        var (startLine, startColumn) = Position(location.GetProperty("start"));
        var (endLine, endColumn) = Position(location.GetProperty("end"));
        if (startLine < 1 || endLine > lines.Length || endLine < startLine)
        {
            return string.Empty;
        }

        var text = string.Join('\n', lines[(startLine - 1)..endLine]);
        var end = text.Length - (lines[endLine - 1].Length - Math.Min(lines[endLine - 1].Length, endColumn - 1));
        var start = Math.Min(startColumn - 1, end);
        return text[start..end].Replace("\r", string.Empty, StringComparison.Ordinal);
    }

    private static (int Line, int Column) Position(JsonElement position) =>
        (position.GetProperty("line").GetInt32(), position.GetProperty("column").GetInt32());
}
