namespace SharedKernel.Forge;

/// <summary>A candidate branch that was built and pushed.</summary>
/// <param name="Branch">The name of the branch.</param>
/// <param name="Sha">The commit that it is at.</param>
/// <param name="Kept">The members that it holds.</param>
/// <param name="Evicted">The members that conflict with it, which stay in the queue.</param>
internal sealed record CandidateBuild(string Branch, string Sha, IReadOnlyList<QueuedPullRequest> Kept, IReadOnlyList<QueuedPullRequest> Evicted);
