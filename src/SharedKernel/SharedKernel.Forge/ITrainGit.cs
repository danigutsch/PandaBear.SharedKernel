namespace SharedKernel.Forge;

/// <summary>The Git work of the train: it builds candidates and re-syncs branches on the machine, where commits can be signed.</summary>
internal interface ITrainGit
{
    /// <summary>
    /// Builds the trunk plus one merge commit per member in a throwaway worktree and pushes it as <paramref name="branch"/>.
    /// A member that conflicts is evicted unless <paramref name="allOrNothing"/> is set, which fails the build instead.
    /// </summary>
    /// <exception cref="GitCommandException"><c>git</c> fails for another reason than a conflict, or the candidate is not signed.</exception>
    Task<CandidateBuild> BuildCandidate(string branch, IReadOnlyList<QueuedPullRequest> members, bool allOrNothing, CancellationToken cancellationToken);

    /// <summary>Rebases the branch of a pull request onto its base in the worktree that holds it, checks the signatures, and pushes it.</summary>
    Task<SyncOutcome> Sync(QueuedPullRequest row, CancellationToken cancellationToken);
}
