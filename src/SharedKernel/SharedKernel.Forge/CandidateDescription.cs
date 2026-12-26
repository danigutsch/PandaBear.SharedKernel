using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SharedKernel.Forge;

/// <summary>Writes the title and the description of a candidate pull request.</summary>
internal static partial class CandidateDescription
{
    /// <summary>Returns the name of the candidate branch for <paramref name="members"/>.</summary>
    public static string Branch(string prefix, IEnumerable<QueuedPullRequest> members) =>
        prefix + string.Join('-', members.Select(static member => member.Number.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Returns the title, which names the members.</summary>
    public static string Title(IEnumerable<QueuedPullRequest> members) =>
        "chore(ci): merge-train candidate for " + string.Join(' ', members.Select(static member => string.Create(CultureInfo.InvariantCulture, $"#{member.Number}")));

    /// <summary>
    /// Returns the description: the members, and the closing references copied from their titles and descriptions. A member
    /// lands inside the candidate and is closed, not merged, so its own closing keywords never fire.
    /// </summary>
    public static string Body(string trunk, IReadOnlyList<QueuedPullRequest> members)
    {
        var closes = members
            .SelectMany(static member => new[] { member.Title, member.Body })
            .SelectMany(static text => ClosingReference().Matches(text))
            .Select(static match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var text = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"Merge-train candidate: `{trunk}` plus one merge commit per member, so one round of checks judges them together.\n")
            .Append("A red candidate is halved and the halves are judged in turn. Nothing here is merged by hand.\n\n## Members\n\n");
        foreach (var member in members)
        {
            text.Append(string.Create(CultureInfo.InvariantCulture, $"- #{member.Number} {member.Title}").TrimEnd()).Append('\n');
        }

        if (closes.Length > 0)
        {
            text.Append("\n## Closes\n\n");
            foreach (var reference in closes)
            {
                text.Append(CultureInfo.InvariantCulture, $"Closes {reference}\n");
            }
        }

        return text.ToString();
    }

    [GeneratedRegex(@"\b(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?)\b:?\s+((?:[A-Za-z0-9._-]+/[A-Za-z0-9._-]+)?#[0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex ClosingReference();
}
