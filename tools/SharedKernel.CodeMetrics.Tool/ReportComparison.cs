using System.Text.Json;

namespace SharedKernel.CodeMetrics.Tool;

/// <summary>Compares the routine scores in two reports from the same project and framework.</summary>
internal static class ReportComparison
{
    /// <summary>Writes additions, removals and changed complexity scores in signature order.</summary>
    internal static int Write(string baseline, string current, string output)
    {
        var before = Read(baseline);
        var after = Read(current);
        var changes = new List<object>();
        foreach (var name in before.Keys.Union(after.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var existed = before.TryGetValue(name, out var previous);
            var exists = after.TryGetValue(name, out var next);
            if (existed && exists && previous.Score == next.Score && previous.Branches == next.Branches)
            {
                continue;
            }

            changes.Add(new
            {
                name,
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

    private static Dictionary<string, (int Score, int Branches, string File, int Line)> Read(string path)
    {
        using var report = JsonDocument.Parse(File.ReadAllBytes(path));
        return report.RootElement.EnumerateArray().SelectMany(type => type.GetProperty("routines").EnumerateArray())
            .ToDictionary(routine => routine.GetProperty("name").GetString()!,
                routine => (routine.GetProperty("cognitiveComplexity").GetInt32(), routine.GetProperty("branchComplexity").GetInt32(),
                    routine.GetProperty("file").GetString()!, routine.GetProperty("line").GetInt32()), StringComparer.Ordinal);
    }
}
