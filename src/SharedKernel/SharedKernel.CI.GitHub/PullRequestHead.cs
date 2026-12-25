namespace SharedKernel.CI.GitHub;

/// <summary>The head of a pull request.</summary>
/// <param name="Sha">The commit that the head branch points at now.</param>
internal sealed record PullRequestHead(string Sha);
