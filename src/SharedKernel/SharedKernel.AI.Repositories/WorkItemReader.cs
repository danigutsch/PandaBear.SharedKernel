using System.Text.RegularExpressions;
using SharedKernel.Forge;
using SharedKernel.Markdown;

namespace SharedKernel.AI.Repositories;

/// <summary>Checks whether an issue is complete enough for a coding agent, and reads what the agent needs.</summary>
/// <remarks>
/// <para>
/// An issue is a work item when it is open, has the label <see cref="WorkItemLabels.Ready"/>, was opened by an allowed account, and has
/// a section <c>Goal</c> with text and a section <c>Acceptance criteria</c> with a checkbox. Sections are headings of any level, as people
/// and issue forms write them; quoted text and code do not count.
/// </para>
/// <para>
/// HTML comments, link reference definitions, and characters that show nothing or reorder the text are removed, because a person who reads
/// the page does not see them. That also happens inside code: what counts as code depends on the renderer, so an exception for it could be
/// used to hide text. Other ways to hide text remain, such as the title of a link.
/// </para>
/// </remarks>
public static partial class WorkItemReader
{
    /// <summary>The title of the section with the goal.</summary>
    internal const string GoalTitle = "Goal";

    /// <summary>The title of the section with the acceptance criteria.</summary>
    internal const string CriteriaTitle = "Acceptance criteria";

    /// <summary>What an issue form writes for a field that was left empty.</summary>
    private const string NoResponse = "_No response_";

    /// <summary>Reads an issue. The text is read only when the issue is open and ready and its author is allowed.</summary>
    /// <param name="issue">The issue.</param>
    /// <param name="allowedAuthors">The accounts that may start an agent, compared ignoring case as forges do.</param>
    /// <returns>The work item, or the problems that the issue has.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static WorkItemReading Read(RepositoryIssue issue, IReadOnlyCollection<string> allowedAuthors)
    {
        ArgumentNullException.ThrowIfNull(issue);
        ArgumentNullException.ThrowIfNull(allowedAuthors);
        var isAllowed = issue.Author.Length > 0 && allowedAuthors.Contains(issue.Author, StringComparer.OrdinalIgnoreCase);
        var problems = Problems(
            (!issue.IsOpen, WorkItemProblem.Closed),
            (!issue.HasLabel(WorkItemLabels.Ready), WorkItemProblem.MissingReadyLabel),
            (!isAllowed, WorkItemProblem.AuthorNotAllowed));
        if (problems.Count > 0)
        {
            return new WorkItemReading(null, problems);
        }

        var description = Visible(issue.Body);
        var lines = description.Split('\n');
        var headings = Headings(lines);
        var goal = Section(lines, headings, GoalTitle);
        var criteria = Section(lines, headings, CriteriaTitle);
        var checkboxes = Checkboxes(lines[criteria]);
        problems = Problems(
            (!HasGoal(lines, headings, goal, criteria), WorkItemProblem.MissingGoal),
            (checkboxes.Count == 0, WorkItemProblem.MissingAcceptanceCriteria));
        return problems.Count > 0
            ? new WorkItemReading(null, problems)
            : new WorkItemReading(new WorkItem(issue.Number, Visible(issue.Title), description, string.Join('\n', lines[goal]).Trim(), checkboxes), problems);
    }

    private static List<WorkItemProblem> Problems(params ReadOnlySpan<(bool Exists, WorkItemProblem Problem)> candidates)
    {
        List<WorkItemProblem> problems = [];
        foreach (var (exists, problem) in candidates)
        {
            if (exists)
            {
                problems.Add(problem);
            }
        }

        return problems;
    }

    private static string Visible(string text)
    {
        var withoutComments = CommentPattern().Replace(text.ReplaceLineEndings("\n"), string.Empty);
        return InvisiblePattern().Replace(LinkDefinitionPattern().Replace(withoutComments, string.Empty), string.Empty).Trim();
    }

    /// <summary>Reads the headings outside code, with the index of the line after each.</summary>
    private static List<(int Next, int Level, string Title)> Headings(string[] lines) =>
    [
        .. MarkdownHeadings.NonFencedLines(lines)
            .Select(static line => (line.Number, Match: HeadingPattern().Match(line.Line)))
            .Where(static line => line.Match.Success)
            .Select(static line => (line.Number, line.Match.Groups["level"].Length, Title(line.Match.Groups["title"].Value))),
    ];

    /// <summary>Removes the closing <c>#</c> characters and a colon from the text of a heading.</summary>
    private static string Title(string text)
    {
        text = text.TrimEnd(' ', '\t');
        var withoutMarks = text.TrimEnd('#');
        var beforeMarks = withoutMarks.TrimEnd(' ', '\t');
        return (beforeMarks.Length < withoutMarks.Length ? beforeMarks : text).TrimEnd(' ', '\t', ':');
    }

    /// <summary>Finds the lines of the first section with a title, including the sections below it.</summary>
    private static Range Section(string[] lines, List<(int Next, int Level, string Title)> headings, string title)
    {
        var index = headings.FindIndex(heading => heading.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return default;
        }

        var end = headings.FindIndex(index + 1, heading => heading.Level <= headings[index].Level);
        return headings[index].Next..(end < 0 ? lines.Length : headings[end].Next - 1);
    }

    /// <summary>Returns whether the goal has text beside headings and the acceptance criteria.</summary>
    private static bool HasGoal(string[] lines, List<(int Next, int Level, string Title)> headings, Range goal, Range criteria)
    {
        var titles = headings.Select(static heading => heading.Next - 1).ToHashSet();
        return Enumerable.Range(goal.Start.Value, goal.End.Value - goal.Start.Value)
            .Where(index => !titles.Contains(index) && (index < criteria.Start.Value || index >= criteria.End.Value))
            .Select(index => lines[index].Trim())
            .Any(static line => line.Length > 0 && line != NoResponse);
    }

    private static List<string> Checkboxes(string[] lines) =>
    [
        .. MarkdownHeadings.NonFencedLines(lines)
            .Select(static line => CheckboxPattern().Match(line.Line))
            .Where(static match => match.Success)
            .Select(static match => match.Groups["text"].Value.Trim()),
    ];

    /// <summary>An HTML comment, which without an end hides the rest.</summary>
    [GeneratedRegex(@"<!--.*?(?:-->|\z)", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex CommentPattern();

    /// <summary>A line that defines the target of links, but not a footnote, which the page shows.</summary>
    [GeneratedRegex(@"^ {0,3}\[(?!\^)[^\]\n]+\]:.*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex LinkDefinitionPattern();

    /// <summary>Zero-width characters, controls of the text direction, variation selectors and tag characters. Joiners stay, because languages and emoji need them.</summary>
    [GeneratedRegex(@"[\u200B\u202A-\u202E\u2060-\u2064\u2066-\u2069\uFE00-\uFE0F\uFEFF]|\uDB40[\uDC00-\uDDEF]", RegexOptions.CultureInvariant)]
    private static partial Regex InvisiblePattern();

    [GeneratedRegex(@"\A {0,3}(?<level>#{1,6})[ \t]+(?<title>[^ \t].*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"\A[ \t]*(?:[-*+]|\d{1,9}[.)])[ \t]+\[[ xX]\][ \t]+(?<text>\S.*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CheckboxPattern();
}
