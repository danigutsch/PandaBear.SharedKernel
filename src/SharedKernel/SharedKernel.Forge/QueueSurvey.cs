namespace SharedKernel.Forge;

/// <summary>Reads the open pull requests of a repository with what a round needs to judge each.</summary>
/// <param name="forge">The forge.</param>
/// <param name="policy">The rules of the repository.</param>
internal sealed class QueueSurvey(IPullRequestForge forge, TrainPolicy policy)
{
    /// <summary>Why a pull request from another repository is left alone.</summary>
    public const string RefusedFork = "its head is in another repository, so its author needs no write access here and its branch name is not a branch of this repository; land it on the forge";

    /// <summary>Why a pull request onto a branch that is neither the trunk nor the head of an open pull request is left alone.</summary>
    public const string RefusedBase = "its base is neither the trunk of the policy nor the branch of an open pull request; land it on the forge";

    /// <summary>Why a pull request whose head or base name starts with a dash is left alone.</summary>
    public const string RefusedName = "the name of its head or its base starts with a dash, and git on this machine could read it as an option";

    /// <summary>Why a draft is left alone. It still holds a pull request that is stacked on it.</summary>
    public const string RefusedDraft = "it is a draft; mark it ready to land it";

    /// <summary>Why a pull request without a branch is left alone when the forge does not tell its topic.</summary>
    public const string RefusedTopic = "it was pushed without a branch and the forge does not tell its topic, so a re-sync could not update it and would open a second pull request";

    /// <summary>Why a pull request without a branch is left alone unless the policy accepts such pull requests.</summary>
    public const string RefusedBranchless = "it was pushed without a branch, which needs no write access; acceptBranchless is off in the policy";

    /// <summary>
    /// Reads the queue. A pull request whose head is in <paramref name="parkedHeads"/> is listed without being judged: a park
    /// is a verdict about a head, and the pull request is judged again as soon as its head moves.
    /// </summary>
    /// <exception cref="ForgeException">The forge refuses a request or does not answer.</exception>
    public async Task<IReadOnlyList<QueuedPullRequest>> Read(IReadOnlyDictionary<long, string> parkedHeads, CancellationToken cancellationToken)
    {
        Dictionary<string, ForgeBranch?> branches = new(StringComparer.Ordinal);
        IReadOnlyList<ActionTask>? tasks = null;
        List<QueuedPullRequest> rows = [];
        var open = await forge.ListOpen(cancellationToken).ConfigureAwait(false);
        var heads = open.Where(static pull => !pull.FromFork).Select(static pull => pull.Head).ToHashSet(StringComparer.Ordinal);
        foreach (var pull in open)
        {
            var row = new QueuedPullRequest(pull.Number, pull.Head, pull.HeadSha, pull.Base, pull.Title, pull.Body, CheckState.None, 0, Mergeable: false) { Topic = pull.Topic };
            if (Refusal(pull, heads) is { } refused)
            {
                // WHY: a refused pull request of this repository is listed as parked, so a pull request stacked on its branch
                // is still held. One from another repository is not listed: its head name is no branch of this repository.
                rows.Add(row with { Refused = refused, Parked = !pull.FromFork });
                continue;
            }

            if (parkedHeads.TryGetValue(pull.Number, out var parked) && parked == pull.HeadSha)
            {
                rows.Add(row with { Parked = true });
                continue;
            }

            // WHY: each base is read once. Most pull requests ask for the trunk, and a stack asks for the same branch repeatedly.
            if (!branches.TryGetValue(pull.Base, out var target))
            {
                target = await forge.FindBranch(pull.Base, cancellationToken).ConfigureAwait(false);
                branches[pull.Base] = target;
            }

            if (target is null)
            {
                // WHY: a base that is gone cannot be merged into; the row parks as a conflict and the queue behind it moves.
                rows.Add(row);
                continue;
            }

            (var status, tasks) = await Judge(pull.HeadSha, target, tasks, cancellationToken).ConfigureAwait(false);

            // WHY: against its own base, never the trunk. A stacked head is behind the trunk by every commit of its parent.
            var behind = await forge.CountBehind(pull.HeadSha, target.CommitId, cancellationToken).ConfigureAwait(false);
            rows.Add(row with { Status = status, Behind = behind, Mergeable = pull.Mergeable });
        }

        return rows;
    }

    // WHY: before anything is read for the pull request. Whoever can open a pull request chooses its head name, so the name
    // of a head from another repository must never select a branch here, and its green checks say nothing about who may land it.
    // A name that starts with a dash is refused because head and base names become arguments of git. A base that is neither
    // the trunk nor the head of an open pull request is refused because the policy names the one branch that may be moved.
    private string? Refusal(OpenPullRequest pull, HashSet<string> heads)
    {
        if (pull.FromFork)
        {
            return RefusedFork;
        }

        return Unsafe(pull, heads) ?? (pull.Draft ? RefusedDraft : Branchless(pull));
    }

    private string? Unsafe(OpenPullRequest pull, HashSet<string> heads)
    {
        if (pull.Head is ['-', ..] || pull.Base is ['-', ..])
        {
            return RefusedName;
        }

        return pull.Base != policy.Trunk && !heads.Contains(pull.Base) ? RefusedBase : null;
    }

    private string? Branchless(OpenPullRequest pull)
    {
        if (!TrainGit.IsBranchless(pull.Head))
        {
            return null;
        }

        return !policy.AcceptBranchless ? RefusedBranchless
            : pull.Topic is null ? RefusedTopic
            : null;
    }

    // Returns the verdict of the checks of a head, and the action tasks when they had to be read to explain a failure.
    private async Task<(CheckState Status, IReadOnlyList<ActionTask>? Tasks)> Judge(string sha, ForgeBranch target, IReadOnlyList<ActionTask>? tasks, CancellationToken cancellationToken)
    {
        var checks = await forge.ReadChecks(sha, cancellationToken).ConfigureAwait(false);
        var status = CheckVerdict.Combine(checks, target.RequiredContexts);
        if (status != CheckState.Failure)
        {
            return (status, tasks);
        }

        tasks ??= await forge.ListTasks(cancellationToken).ConfigureAwait(false);
        return (CheckVerdict.JudgeFailure(checks, target.RequiredContexts, sha, tasks), tasks);
    }
}
