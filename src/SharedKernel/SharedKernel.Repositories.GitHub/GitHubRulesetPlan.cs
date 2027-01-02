using System.Text.Json.Nodes;

namespace SharedKernel.Repositories.GitHub;

/// <summary>Computes the settings that a repository should have from the ones that it has.</summary>
internal static class GitHubRulesetPlan
{
    /// <summary>The name of the ruleset that the sync owns.</summary>
    public const string Name = "default";

    // WHY: A check counts only when GitHub Actions reports it, so another app cannot report it in its place.
    private const int ActionsApp = 15368;

    /// <summary>Returns the merge settings of a repository.</summary>
    public static JsonObject Merging() => new()
    {
        ["allow_squash_merge"] = true,
        ["allow_merge_commit"] = false,
        ["allow_rebase_merge"] = false,
        ["delete_branch_on_merge"] = true,
        ["squash_merge_commit_title"] = "PR_TITLE",
        ["squash_merge_commit_message"] = "PR_BODY",
    };

    /// <summary>Returns the whole ruleset. It has the rules and the bypass actors of <paramref name="current"/> that the configuration does not name.</summary>
    public static JsonObject Ruleset(BranchProtection protection, JsonObject? current)
    {
        List<JsonNode?> rules = [];
        var existing = Rules(current);
        foreach (var rule in Configured(protection))
        {
            var type = Text(rule["type"])!;
            var parameters = (existing.GetValueOrDefault(type)?["parameters"] ?? NewParameters(type))?.DeepClone() as JsonObject;
            foreach (var (name, value) in rule["parameters"] as JsonObject ?? [])
            {
                parameters ??= [];
                parameters[name] = value?.DeepClone();
            }

            rules.Add(parameters is null ? new JsonObject { ["type"] = type } : new JsonObject { ["type"] = type, ["parameters"] = parameters });
            existing.Remove(type);
        }

        foreach (var rule in existing.Values)
        {
            rules.Add(rule.DeepClone());
        }

        return new JsonObject
        {
            ["name"] = Name,
            ["target"] = "branch",
            ["enforcement"] = "active",
            ["bypass_actors"] = current?["bypass_actors"]?.DeepClone() ?? new JsonArray(),
            ["conditions"] = DefaultBranch(),
            ["rules"] = new JsonArray([.. rules]),
        };
    }

    /// <summary>Returns whether a ruleset covers the default branch and nothing else, so that writing it takes no protection from another branch or tag.</summary>
    public static bool CoversOnlyDefaultBranch(JsonObject ruleset) =>
        Text(ruleset["target"]) == "branch" && Covers(ruleset["conditions"], DefaultBranch()) && Covers(DefaultBranch(), ruleset["conditions"]);

    /// <summary>Names what differs: properties of the ruleset and the types of rules.</summary>
    public static IReadOnlyList<string> Changes(JsonObject? current, JsonObject desired)
    {
        var existing = Rules(current);
        return
        [
            .. desired.Where(property => property.Key is not ("name" or "rules" or "bypass_actors") && current is not null && !Covers(current[property.Key], property.Value))
                .Select(static property => property.Key),
            .. Rules(desired).Where(rule => !Covers(existing.GetValueOrDefault(rule.Key), rule.Value)).Select(static rule => rule.Key),
        ];
    }

    /// <summary>Returns whether <paramref name="current"/> has every value of <paramref name="desired"/>. Lists match in any order.</summary>
    public static bool Covers(JsonNode? current, JsonNode? desired) => (current, desired) switch
    {
        (JsonObject left, JsonObject right) => right.All(property => Covers(left[property.Key], property.Value)),
        (JsonArray left, JsonArray right) => left.Count == right.Count && right.All(item => left.Any(other => Covers(other, item))),
        _ => JsonNode.DeepEquals(current, desired),
    };

    /// <summary>Returns the text of a node, or <see langword="null"/> when it is not text.</summary>
    public static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonObject DefaultBranch() => new()
    {
        ["ref_name"] = new JsonObject { ["include"] = new JsonArray("~DEFAULT_BRANCH"), ["exclude"] = new JsonArray() },
    };

    private static Dictionary<string, JsonObject> Rules(JsonObject? ruleset) =>
        (ruleset?["rules"] as JsonArray ?? []).OfType<JsonObject>()
            .Where(static rule => Text(rule["type"]) is not null)
            .ToDictionary(static rule => Text(rule["type"])!, StringComparer.Ordinal);

    private static IEnumerable<JsonObject> Configured(BranchProtection protection)
    {
        yield return new JsonObject { ["type"] = "deletion" };
        yield return new JsonObject { ["type"] = "non_fast_forward" };
        yield return new JsonObject { ["type"] = "required_signatures" };
        yield return new JsonObject
        {
            ["type"] = "pull_request",
            ["parameters"] = new JsonObject
            {
                ["allowed_merge_methods"] = new JsonArray("squash"),
                ["dismiss_stale_reviews_on_push"] = true,
                ["required_approving_review_count"] = protection.RequiredApprovals,
                ["required_review_thread_resolution"] = true,
            },
        };
        yield return new JsonObject
        {
            ["type"] = "required_status_checks",
            ["parameters"] = new JsonObject
            {
                ["required_status_checks"] = new JsonArray(
                    [.. protection.RequiredChecks.Select(static name => new JsonObject { ["context"] = name, ["integration_id"] = ActionsApp })]),
                ["strict_required_status_checks_policy"] = true,
            },
        };
    }

    /// <summary>Returns the parameters that a new rule needs and the configuration does not set.</summary>
    private static JsonObject? NewParameters(string type) => type switch
    {
        "pull_request" => new JsonObject { ["require_code_owner_review"] = false, ["require_last_push_approval"] = false },
        "required_status_checks" => new JsonObject { ["do_not_enforce_on_create"] = true },
        _ => null,
    };
}
