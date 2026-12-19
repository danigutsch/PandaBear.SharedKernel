namespace SharedKernel.Repositories;

/// <summary>The issues of one repository on a forge. Pull requests are not issues, although forges number them together.</summary>
/// <remarks>
/// A refused request or an invalid answer throws <see cref="InvalidOperationException"/>, and a missing answer <see cref="TimeoutException"/>;
/// neither message repeats what the forge answered.
/// </remarks>
public interface IRepositoryIssueStore
{
    /// <summary>Gets the repository, as <c>owner/name</c>.</summary>
    string Repository { get; }

    /// <summary>Lists the open issues that have a label, oldest first.</summary>
    /// <param name="label">The label name.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>The issues; none when the repository does not have the label.</returns>
    Task<IReadOnlyList<RepositoryIssue>> ListOpen(string label, CancellationToken cancellationToken);

    /// <summary>Reads an issue.</summary>
    /// <param name="number">The issue number.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>The issue, or <see langword="null"/> when there is none with that number that the account can see.</returns>
    Task<RepositoryIssue?> Find(long number, CancellationToken cancellationToken);

    /// <summary>Adds a comment.</summary>
    /// <param name="number">The issue number.</param>
    /// <param name="body">The comment in Markdown.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    Task Comment(long number, string body, CancellationToken cancellationToken);

    /// <summary>Adds a label. An issue that has it keeps it.</summary>
    /// <param name="number">The issue number.</param>
    /// <param name="label">The name of a label that the repository has.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    Task AddLabel(long number, string label, CancellationToken cancellationToken);

    /// <summary>Removes a label. An issue without it stays as it is.</summary>
    /// <param name="number">The issue number.</param>
    /// <param name="label">The label name.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    Task RemoveLabel(long number, string label, CancellationToken cancellationToken);
}
