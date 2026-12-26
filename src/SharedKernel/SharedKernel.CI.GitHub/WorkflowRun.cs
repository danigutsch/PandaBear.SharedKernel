namespace SharedKernel.CI.GitHub;

/// <summary>The properties of a GitHub Actions workflow run that the rerun decisions read.</summary>
/// <param name="Id">The run ID, which grows with each run of a workflow.</param>
/// <param name="WorkflowId">The ID of the workflow.</param>
/// <param name="Event">The event that started the run, such as <c>pull_request</c>.</param>
/// <param name="Status">The status, such as <c>in_progress</c> or <c>completed</c>.</param>
/// <param name="Conclusion">The conclusion of a completed run, such as <c>cancelled</c>.</param>
/// <param name="HeadSha">The head commit; for a pull request, the head of its branch.</param>
/// <param name="HeadBranch">The head branch, or <see langword="null"/> when GitHub names none.</param>
/// <param name="HeadRepository">The repository of the head branch, or <see langword="null"/> when it was deleted.</param>
/// <param name="RunAttempt">The attempt, from 1.</param>
/// <param name="RunStartedAt">When the current attempt started.</param>
/// <param name="UpdatedAt">When the run last changed; for a completed run, about when it ended.</param>
/// <param name="Name">The name of the workflow, or <see langword="null"/> when GitHub names none.</param>
internal sealed record WorkflowRun(
    long Id,
    long WorkflowId,
    string Event,
    string? Status,
    string? Conclusion,
    string HeadSha,
    string? HeadBranch,
    WorkflowRunRepository? HeadRepository,
    int RunAttempt,
    DateTimeOffset RunStartedAt,
    DateTimeOffset UpdatedAt,
    string? Name = null);
