using System.Text;

namespace SharedKernel.AI.Repositories;

/// <summary>What <see cref="WorkItemReader"/> found in an issue.</summary>
/// <param name="Item">The work item, or <see langword="null"/> when there are problems.</param>
/// <param name="Problems">The reasons why the issue is not work for an agent.</param>
public sealed record WorkItemReading(WorkItem? Item, IReadOnlyList<WorkItemProblem> Problems)
{
    /// <summary>Returns a comment for the issue that says what to change. It repeats nothing that the issue says.</summary>
    /// <returns>The comment in Markdown, or an empty string when there are no problems.</returns>
    public string Explain()
    {
        if (Problems.Count == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder("An agent cannot start on this issue yet:\n\n");
        foreach (var problem in Problems)
        {
            text.Append("- ").Append(Describe(problem)).Append('\n');
        }

        if (Problems.Contains(WorkItemProblem.MissingGoal) || Problems.Contains(WorkItemProblem.MissingAcceptanceCriteria))
        {
            text.Append("\nText in or after `<!--` does not count, even in code.\n");
        }

        return text.Append("\nAdd the label `").Append(WorkItemLabels.Ready).Append("` again after changing it.").ToString();
    }

    private static string Describe(WorkItemProblem problem) => problem switch
    {
        WorkItemProblem.Closed => "The issue is closed.",
        WorkItemProblem.MissingReadyLabel => $"The label `{WorkItemLabels.Ready}` is missing.",
        WorkItemProblem.AuthorNotAllowed => "Its author is not on the list of accounts that may start an agent. Someone on that list has to open the issue.",
        WorkItemProblem.MissingGoal => $"A section `{WorkItemReader.GoalTitle}` has to say what should change and why.",
        WorkItemProblem.MissingAcceptanceCriteria => $"A section `{WorkItemReader.CriteriaTitle}` needs at least one checkbox, such as `- [ ] An empty table renders as an empty file`.",
        _ => problem.ToString(),
    };
}
