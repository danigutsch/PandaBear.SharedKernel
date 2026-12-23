namespace SharedKernel.GitHubApp;

/// <summary>The outcome of a live check of the App's commits.</summary>
/// <param name="Branch">The scratch branch that the check used.</param>
/// <param name="BranchKept">Whether the branch was left in place.</param>
/// <param name="Commits">The facts of each published commit, in order.</param>
public sealed record LiveVerification(string Branch, bool BranchKept, IReadOnlyList<CommitFacts> Commits)
{
    /// <summary>Gets what differs from a verified commit, for each commit, prefixed with its position.</summary>
    public IReadOnlyList<string> Differences =>
        [.. Commits.SelectMany(static (commit, index) => commit.Differences().Select(difference => $"commit {index + 1} ({commit.Oid}): {difference}"))];

    /// <summary>Gets whether every commit was signed by GitHub with the App as author and GitHub as committer.</summary>
    public bool Passed => Commits.Count > 0 && Differences.Count == 0;
}
