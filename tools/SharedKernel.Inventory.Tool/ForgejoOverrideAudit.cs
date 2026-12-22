using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Finds merges that landed before every required context was green. Nothing can stop a site administrator from doing that and Forgejo keeps no
/// audit log, but a commit status carries <c>created_at</c>, so whether a context was green when a merge happened stays answerable by anyone.
/// A merge counts only after the rule existed, and a context counts against a merge only when it was in force for it: the head carries a
/// status for it, or the repository was already reporting it by then.
/// </summary>
internal static class ForgejoOverrideAudit
{
    // How far back the audit looks: merges, not open pull requests.
    private const int MergesAudited = 30;

    /// <summary>Reads the last merges of one declared repository and judges each against the declared required contexts.</summary>
    /// <exception cref="HttpRequestException">Forgejo did not answer or refused a read.</exception>
    /// <exception cref="InvalidDataException">A response was not in the documented shape, or a time is not a timestamp.</exception>
    public static async Task<ForgejoRepositoryAudit> Run(ForgejoApi api, ForgejoRule wanted, IReadOnlyList<ForgejoKnownOverride> known, CancellationToken ct)
    {
        var repo = wanted.Repository;
        var required = wanted.Contexts.ToHashSet(StringComparer.Ordinal);
        var rules = await api.Array($"repos/{repo}/branch_protections", ct).ConfigureAwait(false);
        var rule = rules.FirstOrDefault(candidate => ForgejoApi.OptionalText(candidate, "branch_name") == wanted.Branch);
        var since = Time(rule is null ? string.Empty : ForgejoApi.OptionalText(rule, "created_at"));
        var audited = new List<(JsonObject Pull, DateTimeOffset MergedAt, IReadOnlyList<(string Context, string State, DateTimeOffset At)> Statuses)>();
        var first = required.ToDictionary(static context => context, static _ => default(DateTimeOffset?), StringComparer.Ordinal);
        if (required.Count > 0)
        {
            var pulls = await api.Array($"repos/{repo}/pulls?state=closed&sort=recentupdate&limit={MergesAudited.ToString(CultureInfo.InvariantCulture)}", ct).ConfigureAwait(false);
            foreach (var pull in pulls.Take(MergesAudited))
            {
                if (Time(ForgejoApi.OptionalText(pull, "merged_at")) is not { } mergedAt || mergedAt < since || Head(pull) is not { } sha)
                {
                    continue;
                }

                var statuses = await Statuses(api, repo, sha, required, ct).ConfigureAwait(false);
                audited.Add((pull, mergedAt, statuses));
                foreach (var (context, _, at) in statuses.Where(status => first[status.Context] is not { } earlier || status.At < earlier))
                {
                    first[context] = at;
                }
            }
        }

        var acknowledged = known.Where(entry => entry.Repository == repo).GroupBy(static entry => entry.Pull).ToDictionary(static group => group.Key, static group => group.First().Reason);
        var found = audited.Select(item => Judge(repo, item.Pull, item.MergedAt, item.Statuses, required, first, acknowledged)).OfType<ForgejoMergeOverride>().ToArray();
        return new(repo, audited.Count, since, first.OrderBy(static pair => pair.Key, StringComparer.Ordinal).ToDictionary(static pair => pair.Key, static pair => pair.Value), found);
    }

    private static ForgejoMergeOverride? Judge(string repo, JsonObject pull, DateTimeOffset mergedAt, IReadOnlyList<(string Context, string State, DateTimeOffset At)> statuses,
        HashSet<string> required, Dictionary<string, DateTimeOffset?> first, Dictionary<long, string> acknowledged)
    {
        var onHead = statuses.Select(static status => status.Context).ToHashSet(StringComparer.Ordinal);
        var green = statuses.Where(static status => status.State == "success").GroupBy(static status => status.Context).ToDictionary(static group => group.Key, static group => group.Min(static status => status.At), StringComparer.Ordinal);
        var late = required.Where(context => (!green.TryGetValue(context, out var at) || at > mergedAt) && (onHead.Contains(context) || first[context] is { } seen && seen <= mergedAt))
            .Order(StringComparer.Ordinal).ToArray();
        if (late.Length == 0)
        {
            return null;
        }

        var number = pull["number"] is JsonValue value && value.TryGetValue<long>(out var parsed) && parsed > 0 ? parsed : throw new InvalidDataException("The Forgejo response was incomplete, oversized or not in the documented shape.");
        var reason = acknowledged.GetValueOrDefault(number);
        return new(repo, number, mergedAt, late, late.ToDictionary(static context => context, context => green.TryGetValue(context, out var at) ? (DateTimeOffset?)at : null, StringComparer.Ordinal), reason is not null, reason ?? string.Empty);
    }

    private static async Task<IReadOnlyList<(string Context, string State, DateTimeOffset At)>> Statuses(ForgejoApi api, string repo, string sha, HashSet<string> required, CancellationToken ct)
    {
        var result = new List<(string, string, DateTimeOffset)>();
        foreach (var status in await api.List($"repos/{repo}/commits/{sha}/statuses", ct).ConfigureAwait(false))
        {
            var context = ForgejoApi.OptionalText(status, "context");
            if (required.Contains(context))
            {
                result.Add((context, ForgejoApi.OptionalText(status, "status"), Time(ForgejoApi.OptionalText(status, "created_at")) ?? throw new InvalidDataException("A commit status of a required context has no creation time.")));
            }
        }

        return result;
    }

    private static string? Head(JsonObject pull)
        => pull["head"]?["sha"] is JsonValue { } sha && sha.TryGetValue<string>(out var commit) && commit.Length > 0 && commit.All(char.IsAsciiHexDigit) ? commit : null;

    private static DateTimeOffset? Time(string value)
        => value.Length == 0 ? null : DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : throw new InvalidDataException("A Forgejo timestamp is not valid.");
}
