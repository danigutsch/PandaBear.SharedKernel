using System.Text.Json;

namespace SharedKernel.Repositories.Forgejo;

/// <summary>Reads what Forgejo answers about the statuses of a commit.</summary>
internal static class ForgejoChecks
{
    /// <summary>Returns the checks of a commit from its combined status.</summary>
    public static CommitChecks Read(JsonElement root)
    {
        var checks = new List<(string Name, bool? Passed)>();
        var pending = new List<string>();
        if (root.TryGetProperty("statuses", out var statuses) && statuses.ValueKind is JsonValueKind.Array)
        {
            foreach (var status in statuses.EnumerateArray())
            {
                Add(status.GetProperty("context").GetString() ?? "", status.GetProperty("status").GetString(), checks, pending);
            }
        }

        var listed = ForgeMerges.Combine(checks, pending);
        var total = root.GetProperty("total_count").GetInt32();
        if (total == 0)
        {
            return new CommitChecks(CommitCheckState.None, 0, []);
        }

        // WHY: The list can be one page of many, so the state that Forgejo computed over all of them decides, and the list only gives names.
        var all = new List<(string Name, bool? Passed)>();
        var waiting = new List<string>();
        Add("", root.GetProperty("state").GetString(), all, waiting);
        return ForgeMerges.Combine(all, waiting) with { Total = total, NotPassed = listed.NotPassed };
    }

    private static void Add(string name, string? state, List<(string Name, bool? Passed)> checks, List<string> pending)
    {
        switch (state)
        {
            case "success":
                checks.Add((name, true));
                break;
            case "skipped":
                checks.Add((name, null));
                break;
            case "pending":
                pending.Add(name);
                break;
            default:
                checks.Add((name, false));
                break;
        }
    }
}
