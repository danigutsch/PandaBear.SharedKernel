namespace SharedKernel.Repositories;

/// <summary>The result of a merge.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Reason">What the forge said when it did not merge, or <see langword="null"/>.</param>
public sealed record PullRequestMerge(PullRequestMergeOutcome Outcome, string? Reason);
