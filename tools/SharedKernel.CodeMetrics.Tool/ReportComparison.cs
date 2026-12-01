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
        var scopedNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rows in new[] { oldRows, newRows })
        {
            foreach (var group in rows.GroupBy(row => row.Name, StringComparer.Ordinal))
            {
                if (group.Skip(1).Any() || group.Any(row => row.FileLocal == true))
                {
                    scopedNames.Add(group.Key);
                }
            }
        }

        var before = oldRows.ToDictionary(Key);
        var after = newRows.ToDictionary(Key);
        (string Name, string? Scope) Key(Routine row) =>
            (row.Name, (row.FileLocal ?? scopedNames.Contains(row.Name)) ? row.File : null);
        var changes = new List<object>();
        foreach (var name in before.Keys.Union(after.Keys).OrderBy(key => key.Name, StringComparer.Ordinal).ThenBy(key => key.Scope, StringComparer.Ordinal))
        {
            var existed = before.TryGetValue(name, out var previous);
            var exists = after.TryGetValue(name, out var next);
            if (existed && exists && previous.Score == next.Score && previous.Branches == next.Branches)
            {
                continue;
            }

            changes.Add(new
            {
                name = name.Name,
                status = !existed ? "added" : !exists ? "removed" : "changed",
                file = exists ? next.File : previous.File,
                line = exists ? next.Line : previous.Line,
                previousCognitive = existed ? previous.Score : (int?)null,
                currentCognitive = exists ? next.Score : (int?)null,
                cognitiveDelta = existed && exists ? next.Score - previous.Score : (int?)null,
                previousBranches = existed ? previous.Branches : (int?)null,
                branchDelta = existed && exists ? next.Branches - previous.Branches : (int?)null,
                currentBranches = exists ? next.Branches : (int?)null
            });
        }

        File.WriteAllText(output, JsonSerializer.Serialize(changes));
        return 0;
    }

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
    private readonly record struct Routine(string Name, int Score, int Branches, string File, int Line, bool? FileLocal);
}
