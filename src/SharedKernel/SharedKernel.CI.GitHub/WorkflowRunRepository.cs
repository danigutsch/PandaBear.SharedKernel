namespace SharedKernel.CI.GitHub;

/// <summary>The repository that holds the head branch of a workflow run.</summary>
/// <param name="FullName">The repository as <c>owner/name</c>.</param>
internal sealed record WorkflowRunRepository(string FullName);
