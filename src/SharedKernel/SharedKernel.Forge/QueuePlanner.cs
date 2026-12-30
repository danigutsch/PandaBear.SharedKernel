using System.Text.RegularExpressions;

namespace SharedKernel.Forge;

/// <summary>Decides what one round of the train does with the queue. It reads nothing and changes nothing.</summary>
internal static partial class QueuePlanner
{
    /// <summary>The reason to park a pull request whose checks failed on a head that is level with its base.</summary>
    public const string ParkRed = "checks red on its own head, which a rebase does not fix";

    /// <summary>The reason to park a pull request that the forge cannot merge.</summary>
    public const string ParkConflict = "conflicts with its base";

    /// <summary>The reason to park a pull request whose contradicted failure one re-sync did not clear.</summary>
    public const string ParkStuck = "a failure that its own run contradicts, and one re-sync did not clear it";

    /// <summary>
    /// Plans a round. A pull request that can land lands first and alone, because landing moves the base under everything
    /// else. Otherwise the pull requests that need a person are parked, and either a batch of behind members becomes a
    /// candidate or one behind branch is re-synced.
    /// </summary>
    /// <param name="rows">Every open pull request, the parked ones included.</param>
    /// <param name="policy">The rules of the repository.</param>
    /// <param name="memory">What earlier rounds learned.</param>
    public static QueueStep Plan(IReadOnlyList<QueuedPullRequest> rows, TrainPolicy policy, QueueMemory memory)
    {
        rows = [.. rows.Where(static row => row.Refused is null || row.Parked)];

        // WHY: the relation is built from every row. A parked parent still holds its child, or the child would land in the
        // parent's branch and read merged while nothing reached the trunk.
        var stacked = StackRelation.Stacked(rows.Select(static row => (row.Head, row.Base)));
        var judged = rows.Where(static row => !row.Parked).ToArray();
        var free = judged.Where(row => !stacked.ContainsKey(row.Head)).ToArray();
        bool IsBehind(QueuedPullRequest row) => policy.RequireUpToDate && row.Behind > 0;

        // WHY: readiness is decided before urgency, so a fix that cannot land never holds a feature that can.
        var ready = free
            .Where(row => row.Base == policy.Trunk && row.Status == CheckState.Success && !IsBehind(row) && row.Mergeable)
            .OrderBy(row => Urgency(row, policy))
            .ThenBy(static row => row.Number)
            .Take(1)
            .ToArray();
        if (ready.Length > 0)
        {
            return QueueStep.Idle with { Merge = ready };
        }

        // WHY: a failure on a behind head is no verdict about the branch yet, and a stacked child is not judged on a status
        // about its position.
        var park = judged
            .Where(row => !stacked.ContainsKey(row.Head) && ((row.Status == CheckState.Failure && !IsBehind(row)) || !row.Mergeable))
            .Select(row => (row, row.Status == CheckState.Failure && !IsBehind(row) && row.Mergeable ? ParkRed : ParkConflict))
            .Concat(judged
                .Where(row => row.Status == CheckState.Contradicted && row.Mergeable && memory.Resynced.Contains(row.Number))
                .Select(static row => (row, ParkStuck)))
            .ToArray();
        if (!policy.RequireUpToDate)
        {
            return QueueStep.Idle with { Park = park };
        }

        var parked = park.Select(static entry => entry.row.Number).ToHashSet();

        // WHY: a pending round on a behind head is not waited for, because the head is rebased whatever that round says.
        var behind = free
            .Where(row => !parked.Contains(row.Number)
                && ((row.Status is CheckState.Success or CheckState.Failure or CheckState.Pending && row.Behind > 0) || row.Status == CheckState.Contradicted))
            .OrderBy(row => Urgency(row, policy))
            .ThenBy(static row => row.Behind)
            .ToArray();
        var members = behind
            .Where(row => row.Status == CheckState.Success
                && row.Mergeable
                && row.Base == policy.Trunk
                && !memory.Culprits.Contains(row.Number)
                && (memory.Suspects is null || memory.Suspects.Contains(row.Number)))
            .ToArray();

        // WHY: one member is cheaper rebased in place, and a narrowed batch never waits, because its members are already here.
        return policy.BatchSize > 1 && members.Length > 1 && (members.Length >= policy.BatchSize || memory.Waited || memory.Suspects is not null)
            ? QueueStep.Idle with { Park = park, Batch = [.. members.Take(policy.BatchSize)] }
            : QueueStep.Idle with { Park = park, Sync = behind.FirstOrDefault() };
    }

    /// <summary>Halves a red batch: the first half is under suspicion, and the rest waits. A half of one is the culprit.</summary>
    public static (IReadOnlyList<long> Suspects, IReadOnlyList<long> Waiting) Narrow(IReadOnlyList<long> members)
    {
        var half = Math.Max(1, members.Count / 2);
        return ([.. members.Take(half)], [.. members.Skip(half)]);
    }

    /// <summary>Returns 0 for a pull request whose title has a type that goes first, and 1 for every other.</summary>
    public static int Urgency(QueuedPullRequest row, TrainPolicy policy) =>
        CommitType().Match(row.Title) is { Success: true } match && policy.FirstTypes.Contains(match.Groups[1].Value, StringComparer.Ordinal) ? 0 : 1;

    [GeneratedRegex(@"\A([A-Za-z0-9_]+)(?:\([^)]*\))?!?:", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex CommitType();
}
