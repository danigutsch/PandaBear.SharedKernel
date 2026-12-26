namespace SharedKernel.Repositories;

/// <summary>Reads a pull request of one repository on a forge, and the issues that its text names in any repository of that forge.</summary>
/// <remarks>
/// A refused request or an invalid answer throws <see cref="InvalidOperationException"/>, and a missing answer <see cref="TimeoutException"/>;
/// neither message repeats what the forge answered. The token of the account is sent only to <see cref="Repository"/>: the text of a
/// pull request chooses the other repositories, which are read anonymously.
/// </remarks>
public interface IPullRequestIssueSource
{
    /// <summary>Gets the repository of the pull requests, as <c>owner/name</c>.</summary>
    string Repository { get; }

    /// <summary>Reads a pull request of <see cref="Repository"/> as the forge has it now.</summary>
    /// <param name="number">The pull request number.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>The pull request.</returns>
    Task<PullRequestDescription> ReadPullRequest(long number, CancellationToken cancellationToken);

    /// <summary>Reads what an issue number of a repository stands for.</summary>
    /// <param name="repository">The repository, as <c>owner/name</c>, compared exactly with <see cref="Repository"/>.</param>
    /// <param name="number">The issue number.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>The issue or pull request, or <see langword="null"/> when the forge shows none with that number: it is missing, deleted or private.</returns>
    Task<ReferencedIssue?> ReadIssue(string repository, long number, CancellationToken cancellationToken);
}
