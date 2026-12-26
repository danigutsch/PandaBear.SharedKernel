using System.Globalization;
using System.Text.RegularExpressions;

namespace SharedKernel.Repositories;

/// <summary>Finds the issues that the title, the description and the branch name of a pull request name.</summary>
internal static partial class IssueLinkReferences
{
    /// <summary>The most distinct references that one pull request may hold.</summary>
    public const int MaxReferences = 32;

    /// <summary>The most characters that the title, the description and the branch name may have together.</summary>
    public const int MaxTextLength = 256 * 1024;

    private const string Target = @"\b:?\s+(?:(?<repository>[A-Za-z0-9._-]+/[A-Za-z0-9._-]+))?#(?<number>[0-9]+)\b";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    /// <summary>
    /// Reads the closing references, a closing verb before <c>#number</c> or <c>owner/name#number</c>, and with
    /// <paramref name="withLinks"/> the linking references, <c>Ref</c>, <c>Refs</c> or <c>Part of</c> before the same.
    /// The description is Markdown, of which only <see cref="PullRequestProse"/> counts; the title and the branch name
    /// are plain text.
    /// </summary>
    /// <param name="repository">The repository of the pull request, which a reference without a repository means.</param>
    /// <param name="title">The title.</param>
    /// <param name="body">The description.</param>
    /// <param name="head">The branch name.</param>
    /// <param name="withLinks">Whether to read the linking references.</param>
    /// <exception cref="InvalidDataException">
    /// The text is longer than <see cref="MaxTextLength"/>, holds more than <see cref="MaxReferences"/> distinct
    /// references, a reference names a repository or a number that cannot be part of a request address, or a closing
    /// verb stands before its reference without white space.
    /// </exception>
    public static IssueLinks Read(string repository, string title, string body, string head, bool withLinks)
    {
        if ((long)title.Length + body.Length + head.Length > MaxTextLength)
        {
            throw new InvalidDataException("The title, description and branch name of the pull request exceed 256 KiB.");
        }

        string[] texts = [title, PullRequestProse.Read(body), head];
        if (texts.SelectMany(Unspaced).Distinct(StringComparer.Ordinal).ToArray() is { Length: > 0 } unspaced)
        {
            // WHY: the forge closes nothing for this form, so its author expects a closing that would not happen.
            throw new InvalidDataException(
                $"A closing verb stands directly before its reference, which the forge does not read as closing: {string.Join(", ", unspaced)}. {ClosingIssueFindings.WriteWithSpace}");
        }

        var closing = Find(ClosingPattern(), repository, texts);
        var linking = withLinks ? Find(LinkingPattern(), repository, texts) : [];
        return closing.Count + linking.Count > MaxReferences
            ? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"The pull request holds more than {MaxReferences} distinct references."))
            : new IssueLinks(closing, linking);
    }

    private static IEnumerable<string> Unspaced(string text) =>
        // WHY: a verb at the end of a repository name, such as my-fix, is part of a reference and not a verb.
        UnspacedClosingPattern().Matches(text)
            .Where(match => match.Index == 0 || text[match.Index - 1] is not ('/' or '-' or '.'))
            .Select(static match => match.Value);

    private static List<IssueLink> Find(Regex pattern, string repository, string[] texts)
    {
        List<IssueLink> found = [];
        foreach (var match in texts.SelectMany(text => pattern.Matches(text)))
        {
            var target = match.Groups["repository"].Success ? match.Groups["repository"].Value : repository;
            if (target.Split('/').Any(static part => part is "." or "..")
                || !long.TryParse(match.Groups["number"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || number < 1)
            {
                throw new InvalidDataException("A reference names an invalid repository or issue number.");
            }

            var link = new IssueLink(target, number);
            if (!found.Contains(link))
            {
                found.Add(link);
            }
        }

        return found;
    }

    [GeneratedRegex(@"\b(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?)" + Target, Options)]
    private static partial Regex ClosingPattern();

    [GeneratedRegex(@"\b(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?)(?::(?:[A-Za-z0-9._-]+/[A-Za-z0-9._-]+)?)?#[0-9]+\b", Options)]
    private static partial Regex UnspacedClosingPattern();

    [GeneratedRegex(@"\b(?:refs?|part\s+of)" + Target, Options)]
    private static partial Regex LinkingPattern();
}
