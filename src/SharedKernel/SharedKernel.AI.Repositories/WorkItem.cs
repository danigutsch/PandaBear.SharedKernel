namespace SharedKernel.AI.Repositories;

/// <summary>An issue that is complete enough for a coding agent, without the text that its page hides.</summary>
/// <remarks>The text is still untrusted: it can hold instructions that its author copied from elsewhere.</remarks>
/// <param name="Number">The number of the issue.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The whole text in Markdown.</param>
/// <param name="Goal">The section <c>Goal</c> in Markdown.</param>
/// <param name="AcceptanceCriteria">The text of each checkbox of the section <c>Acceptance criteria</c>.</param>
public sealed record WorkItem(long Number, string Title, string Description, string Goal, IReadOnlyList<string> AcceptanceCriteria);
