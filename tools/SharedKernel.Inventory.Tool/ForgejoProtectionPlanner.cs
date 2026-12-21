using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the instance and judges it against the declared branch protection, without writing anything.</summary>
internal static class ForgejoProtectionPlanner
{
    // The contexts change when a workflow is renamed, so the last few pull requests are both enough and self-correcting.
    private const int PullsSampled = 5;

    /// <summary>Compares every repository the instance lists with the declaration and records what differs or is unsafe to write.</summary>
    /// <exception cref="HttpRequestException">Forgejo did not answer or refused a read; a partial listing would read as converged, so nothing is judged.</exception>
    /// <exception cref="InvalidDataException">A response was not in the documented shape.</exception>
    public static async Task<ForgejoProtectionPlan> Build(ForgejoApi api, IReadOnlyList<ForgejoRule> rules, IReadOnlyList<ForgejoUnprotectedRepository> unprotected, CancellationToken ct)
    {
        var plan = new ForgejoProtectionPlan();
        var listed = await Discover(api, ct).ConfigureAwait(false);
        if (listed.Count == 0)
        {
            plan.Problems.Add("the API listed no repository at all. A site-administrator token sees at least its own owner, so an empty listing is a lost scope or a changed API shape, not an instance with nothing on it.");
        }

        foreach (var rule in rules.Where(rule => !listed.ContainsKey(rule.Repository)))
        {
            plan.Problems.Add($"{rule.Repository}: declared but not in the API listing. A skipped repository reads exactly like a protected one.");
        }

        var covered = rules.Select(static rule => rule.Repository).Concat(unprotected.Select(static entry => entry.Repository)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var repository in listed.Keys.Where(repository => !covered.Contains(repository)).Order(StringComparer.Ordinal))
        {
            plan.Problems.Add($"{repository}: the API lists it and the declaration does not mention it. Declare it or name it under unprotected with a reason.");
        }

        foreach (var entry in unprotected)
        {
            await JudgeExemption(api, plan, listed, entry, ct).ConfigureAwait(false);
        }

        foreach (var rule in rules)
        {
            await JudgeRule(api, plan, listed, rule, ct).ConfigureAwait(false);
        }

        return plan;
    }

    private static async Task<Dictionary<string, (string DefaultBranch, bool DeleteAfterMerge)>> Discover(ForgejoApi api, CancellationToken ct)
    {
        var found = new Dictionary<string, (string, bool)>(StringComparer.OrdinalIgnoreCase);
        foreach (var kind in new[] { "orgs", "users" })
        {
            foreach (var owner in await api.List($"admin/{kind}", ct).ConfigureAwait(false))
            {
                var name = ForgejoApi.Text(owner, "username");
                foreach (var repo in await api.List($"{kind}/{Uri.EscapeDataString(name)}/repos", ct).ConfigureAwait(false))
                {
                    found[ForgejoApi.Text(repo, "full_name")] = (ForgejoApi.OptionalText(repo, "default_branch"), repo["default_delete_branch_after_merge"]?.GetValue<bool>() ?? false);
                }
            }
        }

        return found;
    }

    private static async Task JudgeExemption(ForgejoApi api, ForgejoProtectionPlan plan, Dictionary<string, (string DefaultBranch, bool DeleteAfterMerge)> listed,
        ForgejoUnprotectedRepository entry, CancellationToken ct)
    {
        if (!listed.ContainsKey(entry.Repository))
        {
            plan.Problems.Add($"{entry.Repository}: exempt from protection but not in the API listing. The entry is finished work nobody deleted, or a name that matches no repository while the real one goes uncovered.");
            return;
        }

        var rules = await api.Array($"repos/{entry.Repository}/branch_protections", ct).ConfigureAwait(false);
        if (rules.Count > 0)
        {
            plan.Problems.Add($"{entry.Repository}: named under unprotected while it still carries a branch protection rule. Exempting it stops the rule being diffed without removing it, so it drifts unread.");
        }
    }

    private static async Task JudgeRule(ForgejoApi api, ForgejoProtectionPlan plan, Dictionary<string, (string DefaultBranch, bool DeleteAfterMerge)> listed,
        ForgejoRule wanted, CancellationToken ct)
    {
        var repo = wanted.Repository;
        if (!listed.TryGetValue(repo, out var facts))
        {
            // WHY: Already a problem: a repository the listing lacks is not read, and positive evidence is never recorded for it.
            return;
        }

        if (facts.DefaultBranch.Length == 0)
        {
            plan.Problems.Add($"{repo}: the API reports no default branch, which is a repository with no commits. A rule written now gates a branch that may never exist.");
        }
        else if (facts.DefaultBranch != wanted.Branch)
        {
            plan.Problems.Add($"{repo}: the rule protects branch '{wanted.Branch}' and the default branch is '{facts.DefaultBranch}'. A rule on another branch leaves every merge to the default ungated, and reads as protected.");
        }

        if (wanted.Contexts.Count > 0)
        {
            await JudgeContexts(api, plan, wanted, ct).ConfigureAwait(false);
        }

        if (facts.DeleteAfterMerge != wanted.DeleteBranchAfterMerge)
        {
            plan.Settings.Add(new(wanted, null, [Difference("delete_branch_after_merge", wanted.DeleteBranchAfterMerge, facts.DeleteAfterMerge)]));
        }

        var live = await api.Array($"repos/{repo}/branch_protections", ct).ConfigureAwait(false);
        var rule = live.FirstOrDefault(candidate => RuleBranch(candidate) == wanted.Branch);
        foreach (var other in live.Where(candidate => !ReferenceEquals(candidate, rule)))
        {
            plan.Undeclared.Add($"{repo}: rule '{ForgejoApi.OptionalText(other, "rule_name")}' for branch '{RuleBranch(other)}' is not declared");
        }

        if (rule is null)
        {
            plan.Creates.Add(wanted);
            return;
        }

        var differences = wanted.ManagedFields.Where(field => !JsonNode.DeepEquals(Live(rule, field.Key), field.Value))
            .Select(field => Difference(field.Key, field.Value.ToJsonString(), Live(rule, field.Key)?.ToJsonString() ?? "absent")).ToArray();
        var settingDrift = plan.Settings.Any(change => change.Rule == wanted);
        if (differences.Length > 0)
        {
            plan.Updates.Add(new(wanted, ForgejoApi.OptionalText(rule, "rule_name"), differences));
        }
        else if (!settingDrift)
        {
            plan.Matching.Add(repo);
        }
    }

    private static async Task JudgeContexts(ForgejoApi api, ForgejoProtectionPlan plan, ForgejoRule wanted, CancellationToken ct)
    {
        var pulls = await api.Array($"repos/{wanted.Repository}/pulls?state=all&limit={PullsSampled.ToString(CultureInfo.InvariantCulture)}", ct).ConfigureAwait(false);
        var seen = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var pull in pulls.Take(PullsSampled))
        {
            if (pull["head"]?["sha"] is not JsonValue { } sha || !sha.TryGetValue<string>(out var commit) || commit.Length == 0 || !commit.All(char.IsAsciiHexDigit))
            {
                continue;
            }

            foreach (var status in await api.Array($"repos/{wanted.Repository}/commits/{commit}/statuses", ct).ConfigureAwait(false))
            {
                if (ForgejoApi.OptionalText(status, "context") is { Length: > 0 } context)
                {
                    seen.Add(context);
                }
            }
        }

        if (pulls.Count == 0)
        {
            plan.Problems.Add($"{wanted.Repository}: no pull request has ever run, so its pull_request contexts have never been emitted. Protecting it now would require a string nothing has produced: open one pull request first and let it report.");
            return;
        }

        var never = wanted.Contexts.Where(context => !seen.Contains(context)).ToArray();
        if (never.Length > 0)
        {
            plan.Problems.Add($"{wanted.Repository}: context(s) [{string.Join(", ", never.Select(static context => $"'{context}'"))}] were never reported by any of the last {pulls.Count.ToString(CultureInfo.InvariantCulture)} pull request(s); seen instead: [{string.Join(", ", seen.Select(static context => $"'{context}'"))}]. A required context that never arrives blocks every pull request forever.");
        }
    }

    private static string RuleBranch(JsonObject rule) => ForgejoApi.OptionalText(rule, "branch_name") is { Length: > 0 } branch ? branch : ForgejoApi.OptionalText(rule, "rule_name");

    private static JsonNode? Live(JsonObject rule, string field)
        => field == "status_check_contexts"
            ? new JsonArray([.. (rule[field] as JsonArray ?? []).Select(static node => node?.GetValue<string>() ?? string.Empty).Order(StringComparer.Ordinal).Select(static context => (JsonNode)context)])
            : rule[field];

    private static string Difference(string field, bool expected, bool actual) => Difference(field, expected ? "true" : "false", actual ? "true" : "false");

    private static string Difference(string field, string expected, string actual) => $"{field} expected {expected}, live {actual}";
}
