namespace SharedKernel.CI.GitHub;

/// <summary>Says what a rerun of the pull request runs of a commit did for one workflow.</summary>
/// <param name="Workflow">The name of the workflow.</param>
/// <param name="RunId">The newest <c>pull_request</c> run of the workflow on the commit, or <see langword="null"/> when it has none.</param>
/// <param name="Rerun">Whether GitHub accepted a rerun of the whole run. A run that has not completed is not rerun.</param>
public sealed record PullRequestRunOutcome(string Workflow, long? RunId, bool Rerun);
