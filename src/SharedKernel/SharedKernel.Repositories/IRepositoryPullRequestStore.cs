namespace SharedKernel.Repositories;

/// <summary>The pull requests of one repository on a forge.</summary>
/// <remarks>
/// A refused request or an invalid answer throws <see cref="InvalidOperationException"/>, and a missing answer <see cref="TimeoutException"/>;
/// neither message repeats what the forge answered.
/// </remarks>
public interface IRepositoryPullRequestStore
{
    /// <summary>Gets the repository, as <c>owner/name</c>.</summary>
    string Repository { get; }

    /// <summary>Finds the open pull request for a branch of this repository. A branch of a fork with the same name does not count.</summary>
    /// <param name="head">The branch with the changes.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>The oldest one, or <see langword="null"/>.</returns>
    Task<RepositoryPullRequest?> FindOpen(string head, CancellationToken cancellationToken);

    /// <summary>Opens a draft pull request. One that the forge does not make a draft is closed again, and the call fails.</summary>
    /// <remarks>
    /// After a timeout or a cancellation the forge may still have opened it. Ask <see cref="FindOpen"/> before trying again, and check
    /// <see cref="RepositoryPullRequest.IsDraft"/> of what it returns.
    /// </remarks>
    /// <param name="draft">The pull request.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>The pull request that the forge created.</returns>
    Task<RepositoryPullRequest> CreateDraft(RepositoryPullRequestDraft draft, CancellationToken cancellationToken);
}
