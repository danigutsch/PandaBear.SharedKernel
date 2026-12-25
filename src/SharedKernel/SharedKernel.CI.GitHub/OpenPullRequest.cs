namespace SharedKernel.CI.GitHub;

/// <summary>The property of an open pull request that the rerun decision reads.</summary>
/// <param name="Head">The head of the pull request.</param>
internal sealed record OpenPullRequest(PullRequestHead Head);
