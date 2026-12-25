namespace SharedKernel.CI.GitHub;

/// <summary>One page of a list of workflow runs, newest first.</summary>
/// <param name="WorkflowRuns">The runs of the page.</param>
internal sealed record WorkflowRunPage(IReadOnlyList<WorkflowRun> WorkflowRuns);
