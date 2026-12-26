namespace SharedKernel.Forge;

/// <summary>A candidate pull request in flight.</summary>
/// <param name="Number">The number of the candidate pull request.</param>
/// <param name="Branch">The candidate branch.</param>
/// <param name="Sha">The commit that the checks judge.</param>
/// <param name="Members">The pull requests that it holds, each at the head that was merged into it.</param>
internal sealed record Candidate(long Number, string Branch, string Sha, IReadOnlyList<QueuedPullRequest> Members);
