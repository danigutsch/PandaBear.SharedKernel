using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>Opens, lands and removes candidate pull requests, for the train and for a stack.</summary>
/// <param name="forge">The forge.</param>
/// <param name="git">Builds the candidate branch.</param>
/// <param name="policy">The rules of the repository.</param>
/// <param name="say">Reports what happens.</param>
internal sealed class Candidates(IPullRequestForge forge, ITrainGit git, TrainPolicy policy, Action<string> say)
{
    /// <summary>Gets the head branches that the forge kept after their pull request landed, by pull request number.</summary>
    public Dictionary<long, string> Stranded { get; } = [];

    /// <summary>
    /// Builds, pushes and opens a candidate. Returns <see langword="null"/> when it could not be made, which is never fatal
    /// for a train: the queue falls back to one pull request at a time.
    /// </summary>
    public async Task<Candidate?> Start(IReadOnlyList<QueuedPullRequest> members, bool allOrNothing, CancellationToken cancellationToken)
    {
        CandidateBuild build;
        try
        {
            build = await git.BuildCandidate(CandidateDescription.Branch(policy.CandidatePrefix, members), members, allOrNothing, cancellationToken).ConfigureAwait(false);
        }
        catch (GitCommandException exception)
        {
            say($"candidate not built: {exception.Message}");
            return null;
        }

        foreach (var evicted in build.Evicted)
        {
            say(Line(evicted, "EVICTED from the candidate, it conflicts with it"));
        }

        if (build.Kept.Count < 2 && !allOrNothing)
        {
            // WHY: a candidate of one costs a pull request and two merges to learn what the round of that member says for free.
            say(string.Create(CultureInfo.InvariantCulture, $"candidate abandoned: {build.Evicted.Count} of {members.Count} members were evicted"));
            await DeleteBranch(build.Branch, cancellationToken).ConfigureAwait(false);
            return null;
        }

        try
        {
            var number = await forge.Open(
                new NewPullRequest(CandidateDescription.Title(build.Kept), CandidateDescription.Body(policy.Trunk, build.Kept), build.Branch, policy.Trunk),
                cancellationToken).ConfigureAwait(false);
            say(string.Create(CultureInfo.InvariantCulture, $"candidate #{number} opened on {build.Branch} with {Numbers(build.Kept)}"));
            return new Candidate(number, build.Branch, build.Sha, build.Kept);
        }
        catch (ForgeException exception)
        {
            say($"candidate pull request not opened: {exception.Message}");
            await DeleteBranch(build.Branch, cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    /// <summary>
    /// Lands a green candidate and tidies its members up. The merge call is never repeated: it may have landed, so the
    /// candidate is read back. Returns whether it landed.
    /// </summary>
    public async Task<bool> Land(Candidate candidate, CancellationToken cancellationToken)
    {
        try
        {
            // WHY: the checks judged the heads that were merged in. A member that moved since would land commits nobody judged.
            foreach (var member in candidate.Members)
            {
                var now = await forge.Read(member.Number, cancellationToken).ConfigureAwait(false);
                if (now.HeadSha != member.Sha || !now.IsOpen)
                {
                    say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number}: #{member.Number} moved or closed since it was built, dropping the candidate"));
                    await Drop(candidate.Number, candidate.Branch, cancellationToken).ConfigureAwait(false);
                    return false;
                }
            }

            try
            {
                await forge.Merge(candidate.Number, new MergeRequest(candidate.Sha, policy.CandidateMergeStyle, DeleteBranch: true), cancellationToken).ConfigureAwait(false);
            }
            catch (ForgeException exception)
            {
                say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number} merge call: {exception.Message}"));
            }

            var landed = await forge.Read(candidate.Number, cancellationToken).ConfigureAwait(false);
            if (!landed.IsMerged)
            {
                say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number} did not merge"));
                return false;
            }
        }
        catch (ForgeException exception)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number} read back: {exception.Message}"));
            return false;
        }

        say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number} MERGED: {Numbers(candidate.Members)}"));

        // WHY: top first. A pull request is closed before the branch below it goes, so no open pull request loses its base.
        foreach (var member in candidate.Members.Reverse())
        {
            await CloseMember(member, candidate.Number, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Closes a candidate pull request and deletes its branch. Left open it would be judged as a queue member.</summary>
    public async Task Drop(long number, string branch, CancellationToken cancellationToken)
    {
        try
        {
            await forge.Close(number, cancellationToken).ConfigureAwait(false);
        }
        catch (ForgeException exception)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"candidate #{number} was not closed: {exception.Message}"));
        }

        await DeleteBranch(branch, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reports whether the head branch of a landed pull request is still on the forge, or <see langword="null"/> when the
    /// forge gave no answer. A pull request without a branch has nothing to delete.
    /// </summary>
    public async Task<bool?> BranchSurvived(string head, CancellationToken cancellationToken)
    {
        if (TrainGit.IsBranchless(head))
        {
            return false;
        }

        try
        {
            return await forge.FindBranch(head, cancellationToken).ConfigureAwait(false) is not null;
        }
        catch (ForgeException)
        {
            return null;
        }
    }

    /// <summary>Records and reports a head branch that outlived its pull request.</summary>
    public void Strand(QueuedPullRequest row)
    {
        Stranded[row.Number] = row.Head;
        say(Line(row, "landed, but the head branch is STILL ON THE FORGE. A pull request stacked on it keeps a base that no longer leads to the trunk; delete the branch and retarget the child by hand"));
    }

    private static string Line(QueuedPullRequest row, string text) => string.Create(CultureInfo.InvariantCulture, $"#{row.Number} {row.Head}: {text}");

    private static string Numbers(IEnumerable<QueuedPullRequest> rows) => string.Join(' ', rows.Select(static row => string.Create(CultureInfo.InvariantCulture, $"#{row.Number}")));

    private async Task CloseMember(QueuedPullRequest member, long candidate, CancellationToken cancellationToken)
    {
        try
        {
            var state = await forge.Read(member.Number, cancellationToken).ConfigureAwait(false);
            if (state.IsMerged || !state.IsOpen)
            {
                say(Line(member, string.Create(CultureInfo.InvariantCulture, $"LANDED in candidate #{candidate}")));
            }
            else
            {
                // WHY: a pull request left open on commits that are already in the trunk reads as work still to do.
                await forge.Comment(
                    member.Number,
                    string.Create(CultureInfo.InvariantCulture, $"Landed in `{policy.Trunk}` inside merge-train candidate #{candidate}. Every commit of this branch is an ancestor of `{policy.Trunk}`, so there is nothing left to merge and this is closed rather than merged."),
                    cancellationToken).ConfigureAwait(false);
                await forge.Close(member.Number, cancellationToken).ConfigureAwait(false);
                say(Line(member, string.Create(CultureInfo.InvariantCulture, $"LANDED in candidate #{candidate}, closed")));
            }
        }
        catch (ForgeException exception)
        {
            say(Line(member, $"landed, but it could not be read or closed: {exception.Message}"));
            return;
        }

        if (TrainGit.IsBranchless(member.Head))
        {
            return;
        }

        ForgeBranch? branch;
        try
        {
            branch = await forge.FindBranch(member.Head, cancellationToken).ConfigureAwait(false);
        }
        catch (ForgeException)
        {
            return;
        }

        if (branch is null)
        {
            return;
        }

        // WHY: only the head that landed is deleted. A branch that moved since holds commits that are in no pull request and not in the trunk.
        if (branch.CommitId != member.Sha)
        {
            Strand(member);
            return;
        }

        await DeleteBranch(member.Head, cancellationToken).ConfigureAwait(false);
        if (await BranchSurvived(member.Head, cancellationToken).ConfigureAwait(false) == true)
        {
            Strand(member);
        }
    }

    private async Task DeleteBranch(string branch, CancellationToken cancellationToken)
    {
        try
        {
            await forge.DeleteBranch(branch, cancellationToken).ConfigureAwait(false);
        }
        catch (ForgeException exception)
        {
            say($"branch {branch} was not deleted: {exception.Message}");
        }
    }
}
