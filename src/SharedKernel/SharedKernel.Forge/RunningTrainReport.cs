using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>Reports on the train that holds the lock of a clone, for an invocation that found it running.</summary>
/// <param name="clone">The clone of the invocation, or <see langword="null"/> when it has none.</param>
/// <param name="time">The clock.</param>
internal sealed class RunningTrainReport(GitClone? clone, TimeProvider time)
{
    /// <summary>Says what the running train does and whether the worktree of this invocation holds a pull request up.</summary>
    /// <exception cref="GitCommandException"><c>git</c> cannot run.</exception>
    public async Task<TrainResult> Say(TrainJournal journal, Action<string> say, CancellationToken cancellationToken)
    {
        say("A merge train is already running on this clone. Not starting a second one: two trains re-sync the same branches and can leave a merged pull request's commits on no branch that reaches the trunk.");
        say("It reads every open pull request each round, so one opened since it started is already in its queue.");
        var joined = new TrainResult(QueueEmptied: false, new Dictionary<long, string>(), new Dictionary<long, string>()) { Joined = true };
        if (journal.ReadRound() is not { } round)
        {
            say("It has published no round yet: give it a minute, then ask again.");
            return joined;
        }

        SayQueue(round, say);
        var (branch, head) = await Here(cancellationToken).ConfigureAwait(false);
        var mine = false;
        foreach (var parked in round.Parked)
        {
            // WHY: by branch, and by commit only for a pull request without a branch. A commit alone would claim the park from every worktree that sits on it.
            var owned = parked.Head == branch || (TrainGit.IsBranchless(parked.Head) && parked.Sha == head);
            mine |= owned;
            say(string.Create(CultureInfo.InvariantCulture, $"  PARKED #{parked.Number} {parked.Head}: {parked.Why}{(owned ? "   <- this worktree" : string.Empty)}"));
        }

        if (mine)
        {
            say("Resolve it here and push. A park is about the head it was measured on, so the running train judges the pull request again as soon as its head moves.");
        }

        return joined with { OwesWork = mine };
    }

    private void SayQueue(TrainRound round, Action<string> say)
    {
        var now = time.GetUtcNow();
        say(string.Create(CultureInfo.InvariantCulture, $"running train: process {round.ProcessId}, {Math.Max(0, (int)(round.Deadline - now).TotalMinutes)} min before it gives up, last round {(int)(now - round.Updated).TotalSeconds}s ago"));
        foreach (var row in round.Queue)
        {
            var doing = round.Merging.Contains(row.Number) ? "merging"
                : round.Candidate?.Members.Contains(row.Number) == true ? string.Create(CultureInfo.InvariantCulture, $"in candidate #{round.Candidate.Number}")
                : round.Syncing == row.Number ? "re-syncing"
                : "waiting on its round";
            say(string.Create(CultureInfo.InvariantCulture, $"  #{row.Number} {row.Head} ({row.Status}, {row.Behind} behind): {doing}"));
        }

        foreach (var stranded in round.Stranded)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"  STRANDED #{stranded.Number} {stranded.Head}: {stranded.Why}"));
        }
    }

    private async Task<(string? Branch, string? Head)> Here(CancellationToken cancellationToken)
    {
        if (clone is null)
        {
            return (null, null);
        }

        var branch = await clone.Try(clone.Root, GitClone.Local, cancellationToken, "rev-parse", "--abbrev-ref", "HEAD").ConfigureAwait(false);
        var head = await clone.Try(clone.Root, GitClone.Local, cancellationToken, "rev-parse", "HEAD").ConfigureAwait(false);
        return (branch.ExitCode == 0 && branch.Output != "HEAD" ? branch.Output : null, head.ExitCode == 0 ? head.Output : null);
    }
}
