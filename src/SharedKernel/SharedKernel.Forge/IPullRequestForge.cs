namespace SharedKernel.Forge;

/// <summary>The pull requests, branches and checks of one repository on a forge, as the merge train and the stack commands use them.</summary>
/// <remarks>Every member throws <see cref="ForgeException"/> when the forge refuses a request, answers something invalid, or does not answer.</remarks>
public interface IPullRequestForge
{
    /// <summary>Gets the repository, as <c>owner/name</c>.</summary>
    string Repository { get; }

    /// <summary>Lists every open pull request, oldest first.</summary>
    /// <param name="ct">The token that cancels the request.</param>
    Task<IReadOnlyList<OpenPullRequest>> ListOpen(CancellationToken ct);

    /// <summary>Reads what became of a pull request.</summary>
    /// <param name="number">The number of the pull request.</param>
    /// <param name="ct">The token that cancels the request.</param>
    Task<PullRequestOutcome> Read(long number, CancellationToken ct);

    /// <summary>Reads the latest status of each check of a commit.</summary>
    /// <param name="sha">The commit.</param>
    /// <param name="ct">The token that cancels the request.</param>
    Task<IReadOnlyList<CommitCheck>> ReadChecks(string sha, CancellationToken ct);

    /// <summary>Finds a branch.</summary>
    /// <param name="name">The name of the branch.</param>
    /// <param name="ct">The token that cancels the request.</param>
    /// <returns>The branch, or <see langword="null"/> when the forge has none with that name.</returns>
    Task<ForgeBranch?> FindBranch(string name, CancellationToken ct);

    /// <summary>Counts the commits of <paramref name="baseSha"/> that <paramref name="headSha"/> does not contain.</summary>
    /// <param name="headSha">The head of a pull request.</param>
    /// <param name="baseSha">The commit that its base branch is at.</param>
    /// <param name="ct">The token that cancels the request.</param>
    Task<int> CountBehind(string headSha, string baseSha, CancellationToken ct);

    /// <summary>Lists the jobs of the CI runs of the repository.</summary>
    /// <param name="ct">The token that cancels the request.</param>
    Task<IReadOnlyList<ActionTask>> ListTasks(CancellationToken ct);

    /// <summary>Asks the forge to land a pull request. A caller never repeats the call: it reads the pull request back with <see cref="Read"/>.</summary>
    /// <param name="number">The number of the pull request.</param>
    /// <param name="request">The judged head and how to land it.</param>
    /// <param name="ct">The token that cancels the request.</param>
    Task Merge(long number, MergeRequest request, CancellationToken ct);

    /// <summary>Opens a pull request.</summary>
    /// <param name="pullRequest">The pull request.</param>
    /// <param name="ct">The token that cancels the request.</param>
    /// <returns>The number that the forge gave it.</returns>
    Task<long> Open(NewPullRequest pullRequest, CancellationToken ct);

    /// <summary>Closes a pull request without landing it.</summary>
    /// <param name="number">The number of the pull request.</param>
    /// <param name="ct">The token that cancels the request.</param>
    Task Close(long number, CancellationToken ct);

    /// <summary>Adds a comment to a pull request.</summary>
    /// <param name="number">The number of the pull request.</param>
    /// <param name="body">The text.</param>
    /// <param name="ct">The token that cancels the request.</param>
    Task Comment(long number, string body, CancellationToken ct);

    /// <summary>Deletes a branch.</summary>
    /// <param name="name">The name of the branch.</param>
    /// <param name="ct">The token that cancels the request.</param>
    Task DeleteBranch(string name, CancellationToken ct);
}
