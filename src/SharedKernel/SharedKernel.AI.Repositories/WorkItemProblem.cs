namespace SharedKernel.AI.Repositories;

/// <summary>A reason why an issue is not work for an agent.</summary>
public enum WorkItemProblem
{
    /// <summary>The issue is closed.</summary>
    Closed,

    /// <summary>The issue does not have the label <see cref="WorkItemLabels.Ready"/>.</summary>
    MissingReadyLabel,

    /// <summary>The account that opened the issue may not start agents.</summary>
    AuthorNotAllowed,

    /// <summary>There is no section <c>Goal</c> with text.</summary>
    MissingGoal,

    /// <summary>There is no section <c>Acceptance criteria</c> with a checkbox that has text.</summary>
    MissingAcceptanceCriteria,
}
