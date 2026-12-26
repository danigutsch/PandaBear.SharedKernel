using System.Globalization;
using System.Text.RegularExpressions;

namespace SharedKernel.Forge;

/// <summary>The Git work of the train in one clone.</summary>
/// <param name="git">Runs <c>git</c>.</param>
/// <param name="policy">The rules of the repository.</param>
/// <param name="verifySignatures">Whether a head that is not signed is refused. Only a test with a clone that holds no key turns it off.</param>
internal sealed partial class TrainGit(GitClone git, TrainPolicy policy, bool verifySignatures = true) : ITrainGit
{
    /// <summary>The start of the reason that holds a re-sync without parking the pull request.</summary>
    public const string Uncommitted = "the worktree has uncommitted changes";

    /// <summary>Reports whether <paramref name="reference"/> is the head of a pull request that was pushed without a branch.</summary>
    public static bool IsBranchless(string reference) => BranchlessHead().IsMatch(reference);

    /// <inheritdoc />
    public async Task<CandidateBuild> BuildCandidate(string branch, IReadOnlyList<QueuedPullRequest> members, bool allOrNothing, CancellationToken cancellationToken)
    {
        var trunk = $"{policy.Remote}/{policy.Trunk}";
        await git.Run(git.Root, GitClone.Network, cancellationToken, ["fetch", "--quiet", policy.Remote, policy.Trunk, .. members.Select(static member => member.Sha)]).ConfigureAwait(false);
        var area = Directory.CreateTempSubdirectory("merge-train-candidate-").FullName;
        try
        {
            // WHY: a throwaway worktree, because the checkouts of the clone belong to the sessions that work in them.
            await git.Run(git.Root, GitClone.Local, cancellationToken, "worktree", "add", "--quiet", "--detach", "--force", area, trunk).ConfigureAwait(false);
            List<QueuedPullRequest> kept = [];
            List<QueuedPullRequest> evicted = [];
            foreach (var member in members)
            {
                // WHY: merged, never rebased. The head of the member stays an ancestor of what lands, which is how the forge sees it as landed.
                var message = string.Create(CultureInfo.InvariantCulture, $"train: #{member.Number} {member.Title}");
                var merged = await git.Try(area, GitClone.Local, cancellationToken, "merge", "--no-ff", "--no-edit", "-m", message, member.Sha).ConfigureAwait(false);
                if (merged.ExitCode == 0)
                {
                    kept.Add(member);
                    continue;
                }

                await git.Try(area, GitClone.Local, cancellationToken, "merge", "--abort").ConfigureAwait(false);

                // WHY: exit code 1 is a conflict. Any other is true of every member in turn, so evicting on it would blame the branches.
                if (merged.ExitCode != 1 || allOrNothing)
                {
                    throw new GitCommandException(string.Create(CultureInfo.InvariantCulture, $"#{member.Number} {member.Head} does not merge into the candidate (exit code {merged.ExitCode}): {merged.Tail}"));
                }

                evicted.Add(member);
            }

            await RequireSigned(area, $"{trunk}..HEAD", "candidate", cancellationToken).ConfigureAwait(false);
            var sha = await git.Run(area, GitClone.Local, cancellationToken, "rev-parse", "HEAD").ConfigureAwait(false);

            // WHY: no hook. It would check the throwaway worktree, which lacks the untracked files of a real checkout; the round of the candidate is the check.
            await git.Run(area, GitClone.Network, cancellationToken, "push", "--quiet", "--no-verify", "--force", policy.Remote, $"HEAD:refs/heads/{branch}").ConfigureAwait(false);
            return new CandidateBuild(branch, sha, kept, evicted);
        }
        finally
        {
            await git.Try(git.Root, GitClone.Local, CancellationToken.None, "worktree", "remove", "--force", area).ConfigureAwait(false);
            if (Directory.Exists(area))
            {
                Directory.Delete(area, recursive: true);
            }
        }
    }

    /// <summary>
    /// Returns the push that updates a pull request without a branch. The forge creates no branch for it and identifies it by
    /// the topic it was opened with: a push with another topic, such as the name of a local branch, opens a second pull request.
    /// </summary>
    public static string[] BranchlessPush(string remote, string @base, string topic) =>
        ["push", "--quiet", remote, $"HEAD:refs/for/{@base}", "-o", $"topic={topic}", "-o", "force-push=true"];

    private static string Short(string? sha) => sha is null ? "no commit" : sha[..Math.Min(12, sha.Length)];

    /// <inheritdoc />
    public async Task<SyncOutcome> Sync(QueuedPullRequest row, CancellationToken cancellationToken)
    {
        try
        {
            var worktrees = await git.Worktrees(cancellationToken).ConfigureAwait(false);
            var branchless = IsBranchless(row.Head);

            // WHY: a pull request without a branch shares only its commit with the clone, so the worktree is found by that commit.
            // The name of the local branch there is not its topic: the forge names the topic.
            var (worktree, head, branch) = worktrees.FirstOrDefault(entry => branchless ? entry.Head == row.Sha && entry.Branch is not null : entry.Branch == row.Head);
            if (worktree is null || branch is null)
            {
                return new SyncOutcome(branchless ? "no worktree of this clone has this head checked out" : "no worktree of this clone holds the branch", null);
            }

            // WHY: the push would publish whatever the local branch holds. Only the head that the forge judged is rebased.
            if (head != row.Sha)
            {
                return new SyncOutcome($"the local branch is at {Short(head)} and the forge at {Short(row.Sha)}; push or fetch first, so the rebase starts from what the forge has", null);
            }

            return await Rebase(row, worktree, branch, branchless, cancellationToken).ConfigureAwait(false);
        }
        catch (GitCommandException exception)
        {
            // WHY: a fetch or push that got no answer may pass next round. The caller counts failures per head, so a branch that never passes is parked.
            return new SyncOutcome(null, exception.Message);
        }
    }

    private async Task<SyncOutcome> Rebase(QueuedPullRequest row, string worktree, string branch, bool branchless, CancellationToken cancellationToken)
    {
        if (branch == row.Base)
        {
            return new SyncOutcome($"{branch} is the base branch, not a pull request branch", null);
        }

        var changes = await git.Run(worktree, GitClone.Local, cancellationToken, "status", "--porcelain").ConfigureAwait(false);
        if (changes.Length > 0)
        {
            return new SyncOutcome(null, Uncommitted);
        }

        var target = $"{policy.Remote}/{row.Base}";
        await git.Run(worktree, GitClone.Network, cancellationToken, "fetch", "--quiet", policy.Remote, row.Base).ConfigureAwait(false);
        var rebased = await git.Try(worktree, GitClone.Local, cancellationToken, "rebase", target).ConfigureAwait(false);
        if (rebased.ExitCode != 0)
        {
            await git.Try(worktree, GitClone.Local, cancellationToken, "rebase", "--abort").ConfigureAwait(false);
            return new SyncOutcome($"the rebase onto {target} conflicts and needs its author", null);
        }

        if (verifySignatures && (await git.UnsignedCommits(worktree, $"{target}..HEAD", cancellationToken).ConfigureAwait(false)) is { Count: > 0 } unsigned)
        {
            return new SyncOutcome($"the rebased commits are not signed ({string.Join(", ", unsigned)}); check commit.gpgsign and user.signingkey", null);
        }

        string[] push;
        if (branchless)
        {
            if (row.Topic is null)
            {
                return new SyncOutcome("the forge does not tell the topic of this pull request, so a push could not update it", null);
            }

            push = BranchlessPush(policy.Remote, row.Base, row.Topic);
        }
        else
        {
            push = ["push", "--quiet", $"--force-with-lease=refs/heads/{branch}:{row.Sha}", policy.Remote, $"HEAD:refs/heads/{branch}"];
        }

        var pushed = await git.Run(worktree, GitClone.Local, cancellationToken, "rev-parse", "HEAD").ConfigureAwait(false);
        await git.Run(worktree, GitClone.Network, cancellationToken, push).ConfigureAwait(false);
        return new SyncOutcome(null, null, pushed);
    }

    private async Task RequireSigned(string directory, string range, string what, CancellationToken cancellationToken)
    {
        if (verifySignatures && (await git.UnsignedCommits(directory, range, cancellationToken).ConfigureAwait(false)) is { Count: > 0 } unsigned)
        {
            throw new GitCommandException($"The {what} has commits that are not signed ({string.Join(", ", unsigned)}); check commit.gpgsign and user.signingkey.");
        }
    }

    [GeneratedRegex(@"\Arefs/pull/[0-9]+/head\z", RegexOptions.CultureInvariant)]
    private static partial Regex BranchlessHead();
}
