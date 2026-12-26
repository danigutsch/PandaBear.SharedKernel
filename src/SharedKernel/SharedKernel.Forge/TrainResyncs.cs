using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>Re-syncs behind branches for a train and counts the attempts that did not finish, per head.</summary>
/// <param name="train">What the train works with.</param>
/// <param name="parks">Receives a branch that cannot be re-synced.</param>
/// <param name="say">Reports what happens.</param>
internal sealed class TrainResyncs(TrainParts train, TrainParks parks, Action<string> say)
{
    private const int Attempts = 2;
    private readonly Dictionary<long, (string Sha, int Failures)> _failures = [];
    private readonly Dictionary<string, long> _misdirected = new(StringComparer.Ordinal);

    /// <summary>Forgets what was counted against a pull request, because its head moved.</summary>
    public void Forget(long number) => _failures.Remove(number);

    /// <summary>Rebases one behind branch onto its base and pushes it, or parks it when that cannot work on this head.</summary>
    public async Task Sync(QueuedPullRequest row, CancellationToken cancellationToken)
    {
        var outcome = await train.Git.Sync(row, cancellationToken).ConfigureAwait(false);
        if (outcome.Park is { } why)
        {
            parks.Park(row, why);
        }
        else if (outcome.Failure is { } failure)
        {
            // WHY: one failure cannot be told from a dropped connection. A second on the same head is about the branch.
            var failures = _failures.TryGetValue(row.Number, out var seen) && seen.Sha == row.Sha ? seen.Failures + 1 : 1;
            _failures[row.Number] = (row.Sha, failures);
            say(string.Create(CultureInfo.InvariantCulture, $"#{row.Number} {row.Head}: re-sync did not finish: {failure}"));
            if (failures >= Attempts)
            {
                parks.Park(row, string.Create(CultureInfo.InvariantCulture, $"the re-sync failed {Attempts} rounds running on this head: {failure}"));
            }
        }
        else
        {
            _failures.Remove(row.Number);
            if (await Arrived(row, outcome.Pushed, cancellationToken).ConfigureAwait(false))
            {
                say(string.Create(CultureInfo.InvariantCulture, $"#{row.Number} {row.Head}: re-synced {row.Behind} behind -> 0, signed, pushed"));
            }
        }
    }

    /// <summary>
    /// Returns the rows with every pull request held that carries a commit which a re-sync pushed for another pull request.
    /// Such a pull request is a second one that the forge opened for the same change, and it is not merged in this run.
    /// </summary>
    public IReadOnlyList<QueuedPullRequest> HoldDuplicates(IReadOnlyList<QueuedPullRequest> rows)
    {
        if (_misdirected.Count == 0)
        {
            return rows;
        }

        List<QueuedPullRequest> held = [];
        foreach (var row in rows)
        {
            var duplicate = !row.Parked && _misdirected.TryGetValue(row.Sha, out var original) && original != row.Number;
            if (duplicate)
            {
                parks.Park(row, string.Create(CultureInfo.InvariantCulture, $"it carries the commit that the re-sync of #{_misdirected[row.Sha]} pushed, so the forge opened it as a second pull request for the same change; close one of the two by hand"));
            }

            held.Add(duplicate ? row with { Parked = true } : row);
        }

        return held;
    }

    // Reports whether the push moved the pull request. Only a push without a branch can miss it: the forge matches it by topic.
    private async Task<bool> Arrived(QueuedPullRequest row, string? pushed, CancellationToken cancellationToken)
    {
        if (pushed is null || !TrainGit.IsBranchless(row.Head))
        {
            return true;
        }

        string? now;
        try
        {
            var after = await train.Forge.Read(row.Number, cancellationToken).ConfigureAwait(false);
            now = after.HeadSha;
        }
        catch (ForgeException)
        {
            now = null;
        }

        if (now == pushed)
        {
            return true;
        }

        _misdirected[pushed] = row.Number;
        parks.Park(row, "the push did not move this pull request, so the forge may have opened a second one for the pushed commit; that one is not merged in this run");
        return false;
    }
}
