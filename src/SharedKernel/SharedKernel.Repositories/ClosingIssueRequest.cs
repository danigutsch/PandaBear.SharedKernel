namespace SharedKernel.Repositories;

/// <summary>The pull request that <see cref="ClosingIssueVerifier"/> checks, as the event of a workflow names it.</summary>
/// <param name="PullRequest">The pull request number, as text.</param>
/// <param name="Head">The full ID of the commit that the pull request head must have.</param>
/// <param name="LinkedLabel">
/// The label that makes a linked issue count, or <see langword="null"/> when only closing references count. See
/// <see cref="ClosingIssueVerifier.Run(IPullRequestIssueSource, ClosingIssueRequest, TextWriter, TextWriter, CancellationToken)"/>.
/// </param>
public sealed record ClosingIssueRequest(string PullRequest, string Head, string? LinkedLabel)
{
    /// <summary>
    /// Gets whether a pull request that names no issue passes. A reference that the pull request does write must still be
    /// usable.
    /// </summary>
    public bool AllowNoReference { get; init; }
}
