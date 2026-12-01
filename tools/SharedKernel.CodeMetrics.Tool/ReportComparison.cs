using System.Text.Json;

namespace SharedKernel.CodeMetrics.Tool;

/// <summary>Compares the routine scores in two reports from the same project and framework.</summary>
internal static class ReportComparison
{
    /// <summary>Writes additions, removals and changed complexity scores in signature order.</summary>
    internal static int Write(string baseline, string current, string output)
    {
        var oldRows = Read(baseline);
        var newRows = Read(current);
        var scopedNames = FileScopedNames(oldRows).Concat(FileScopedNames(newRows)).ToHashSet(StringComparer.Ordinal);
        (string Name, string? Scope) Key(Routine row) =>
            (row.Name, (row.FileLocal ?? scopedNames.Contains(row.Name)) ? row.File : null);

        if (oldRows.GroupBy(Key).Any(group => group.Skip(1).Any()) || newRows.GroupBy(Key).Any(group => group.Skip(1).Any()))
        {
            Console.Error.WriteLine("Re-measure both revisions with the current tool. A report contains indistinguishable routine signatures.");
            return 2;
        }

        var before = oldRows.ToDictionary(Key);
        var after = newRows.ToDictionary(Key);
        var changes = new List<object>();
        foreach (var name in before.Keys.Union(after.Keys).OrderBy(key => key.Name, StringComparer.Ordinal).ThenBy(key => key.Scope, StringComparer.Ordinal))
        {
            before.TryGetValue(name, out var previous);
            after.TryGetValue(name, out var next);
            if (previous?.Score == next?.Score && previous?.Branches == next?.Branches)
            {
                continue;
            }

            var location = next ?? previous!;
            changes.Add(new
            {
                name = name.Name,
                status = previous is null ? "added" : next is null ? "removed" : "changed",
                file = location.File,
                line = location.Line,
                previousCognitive = previous?.Score,
                currentCognitive = next?.Score,
                cognitiveDelta = next?.Score - previous?.Score,
                previousBranches = previous?.Branches,
                branchDelta = next?.Branches - previous?.Branches,
                currentBranches = next?.Branches
            });
        }

        File.WriteAllText(output, JsonSerializer.Serialize(changes));
        return 0;
    }

    private static IEnumerable<string> FileScopedNames(Routine[] rows) =>
        rows.GroupBy(row => row.Name, StringComparer.Ordinal)
            .Where(group => group.Skip(1).Any() || group.Any(row => row.FileLocal == true))
            .Select(group => group.Key);

    private static Routine[] Read(string path)
    {
        using var report = JsonDocument.Parse(File.ReadAllBytes(path));
        return report.RootElement.EnumerateArray().SelectMany(type =>
        {
            bool? fileLocal = type.TryGetProperty("fileLocal", out var scope) ? scope.GetBoolean() : null;
            return type.GetProperty("routines").EnumerateArray().Select(routine => new Routine(
                routine.GetProperty("name").GetString()!, routine.GetProperty("cognitiveComplexity").GetInt32(),
                routine.GetProperty("branchComplexity").GetInt32(), routine.GetProperty("file").GetString()!,
                routine.GetProperty("line").GetInt32(), fileLocal));
        }).ToArray();
    }

    /// <summary>A routine measurement, with optional scope metadata for older reports.</summary>
    private sealed record Routine(string Name, int Score, int Branches, string File, int Line, bool? FileLocal);
}
