using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.CodeMetrics;

/// <summary>Compares the routine scores in two reports from the same project and framework.</summary>
public static class ReportComparison
{
    /// <summary>Writes additions, removals and changed complexity scores in signature order.</summary>
    /// <param name="baseline">The earlier report.</param>
    /// <param name="current">The later report.</param>
    /// <param name="output">The file that receives the changes.</param>
    /// <param name="error">Receives the reason of a failure.</param>
    /// <returns>0, or 2 for an invalid input.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static int Write(string baseline, string current, string output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            WriteChanges(Read(baseline), Read(current), output);
            return 0;
        }
        catch (Exception failure) when (failure is JsonException or InvalidDataException or IOException or UnauthorizedAccessException
            or InvalidOperationException or KeyNotFoundException)
        {
            error.WriteLine(failure.Message);
            return 2;
        }
    }

    private static void WriteChanges(Routine[] oldRows, Routine[] newRows, string output)
    {
        static (string Name, string? Scope) Key(Routine row) => (row.Name, row.FileLocal ? row.File : null);

        if (oldRows.GroupBy(Key).Any(group => group.Skip(1).Any()) || newRows.GroupBy(Key).Any(group => group.Skip(1).Any()))
        {
            throw new InvalidDataException("A report repeats a routine signature.");
        }

        var before = oldRows.ToDictionary(Key);
        var after = newRows.ToDictionary(Key);
        var changes = new JsonArray();
        foreach (var name in before.Keys.Union(after.Keys).OrderBy(key => key.Name, StringComparer.Ordinal).ThenBy(key => key.Scope, StringComparer.Ordinal))
        {
            before.TryGetValue(name, out var previous);
            after.TryGetValue(name, out var next);
            if (previous?.Score == next?.Score && previous?.Branches == next?.Branches)
            {
                continue;
            }

            var location = next ?? previous!;
            changes.Add((JsonNode)new JsonObject
            {
                ["name"] = name.Name,
                ["status"] = previous is null ? "added" : next is null ? "removed" : "changed",
                ["file"] = location.File,
                ["line"] = location.Line,
                ["previousCognitive"] = previous?.Score,
                ["currentCognitive"] = next?.Score,
                ["cognitiveDelta"] = next?.Score - previous?.Score,
                ["previousBranches"] = previous?.Branches,
                ["branchDelta"] = next?.Branches - previous?.Branches,
                ["currentBranches"] = next?.Branches,
            });
        }

        File.WriteAllText(output, changes.ToJsonString());
    }

    private static Routine[] Read(string path)
    {
        using var report = JsonDocument.Parse(BoundedReader.ReadAllBytes(path, BoundedReader.ReportFileLimit));
        return report.RootElement.EnumerateArray().SelectMany(type =>
        {
            var fileLocal = type.TryGetProperty("fileLocal", out var scope)
                ? scope.GetBoolean()
                : throw new InvalidDataException("A measured type has no fileLocal; compare reports written by the measure command.");
            return type.GetProperty("routines").EnumerateArray().Select(routine => new Routine(
                routine.GetProperty("name").GetString()!, routine.GetProperty("cognitiveComplexity").GetInt32(),
                routine.GetProperty("branchComplexity").GetInt32(), routine.GetProperty("file").GetString()!,
                routine.GetProperty("line").GetInt32(), fileLocal));
        }).ToArray();
    }

    /// <summary>A routine measurement and whether its type is scoped to its source file.</summary>
    private sealed record Routine(string Name, int Score, int Branches, string File, int Line, bool FileLocal);
}
