using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.Markdown;

namespace SharedKernel.Repositories;

/// <summary>
/// The text rules of <c>verify-links</c>: lines, fenced code, headings and their anchors, link targets, and the issue
/// and pull request references that <see cref="IssueReferenceRules"/> finds. Whitespace, word boundaries, lowercasing,
/// line breaks, percent-decoding, and URL parsing follow Python's <c>str</c>, <c>re</c>, and <c>urllib.parse</c>, so
/// that results match the Python link linter that the command replaces. Heading anchors follow GitHub's instead,
/// because GitHub renders the documents.
/// </summary>
internal static partial class MarkdownLinkRules
{
    /// <summary>
    /// The finding for a direct GitHub issue or pull request URL.
    /// </summary>
    public const string GitHubIssueOrPullRequestUrl = IssueReferenceRules.GitHubIssueOrPullRequestUrl;

    private const string Space = PythonText.Space;

    /// <summary>
    /// Splits text into lines as Python's universal newlines and <c>str.splitlines</c> do.
    /// </summary>
    public static List<string> SplitLines(string text)
    {
        List<string> lines = [];
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] is '\n' or '\r' or '\v' or '\f' or '\x1C' or '\x1D' or '\x1E' or '\x85' or '\u2028' or '\u2029')
            {
                lines.Add(text[start..index]);
                if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                {
                    index++;
                }

                start = index + 1;
            }
        }

        if (start < text.Length)
        {
            lines.Add(text[start..]);
        }

        return lines;
    }

    /// <summary>
    /// Returns the one-based number and content of each line outside fenced code. Fence lines are left out.
    /// </summary>
    public static IEnumerable<(int Number, string Line)> NonFencedLines(IReadOnlyList<string> lines)
        => MarkdownHeadings.NonFencedLines(lines);

    /// <summary>
    /// Returns the anchors of the headings in <paramref name="text"/>. Every line outside fenced code that starts with
    /// <c>#</c> after leading whitespace is a heading. Its anchor is the one GitHub generates, as github-slugger
    /// reproduces it: the lowercased text keeps letters, marks, decimal and letter numbers, connector punctuation such
    /// as <c>_</c>, spaces, and <c>-</c>, and each space becomes <c>-</c>. HTML tags drop, and so do underscores that
    /// delimit emphasis outside code spans. A repeated slug gets the suffix <c>-1</c>, <c>-2</c>, and so on.
    /// </summary>
    public static HashSet<string> Anchors(string text) =>
        MarkdownHeadings.Read(SplitLines(text)).Select(static heading => heading.Anchor).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Returns the issue and pull request reference findings of a line outside fenced code.
    /// </summary>
    public static IEnumerable<string> PolicyFindings(string line) => IssueReferenceRules.Findings(line, ReferenceSyntax.Text);

    /// <summary>
    /// Returns the link targets of a line outside fenced code: inline links up to the first <c>)</c>, reference
    /// definitions, and autolinks that hold <c>://</c> or start with <c>#</c>. An inline link without a target yields
    /// an empty string.
    /// </summary>
    public static IEnumerable<string> LinkTargets(string line)
    {
        var searchStart = 0;
        while (true)
        {
            var start = line.IndexOf("](", searchStart, StringComparison.Ordinal);
            var end = start < 0 ? -1 : line.IndexOf(')', start + 2, StringComparison.Ordinal);
            if (end < 0)
            {
                break;
            }

            yield return SplitSpace(line[(start + 2)..end]).FirstOrDefault() ?? string.Empty;
            searchStart = end + 1;
        }

        var reference = ReferenceDefinitionPattern().Match(line);
        if (reference.Success)
        {
            yield return reference.Groups[1].Value;
        }

        foreach (Match autolink in AutolinkPattern().Matches(line))
        {
            var target = autolink.Groups[1].Value;
            if (target.Contains("://", StringComparison.Ordinal) || target.StartsWith('#', StringComparison.Ordinal))
            {
                yield return target;
            }
        }
    }

    /// <summary>
    /// Removes surrounding whitespace and angle brackets from a link target.
    /// </summary>
    public static string NormalizeTarget(string target) => TrimSpace(TrimSpace(target).Trim('<', '>'));

    /// <summary>
    /// Reports whether a target is a URL, <c>mailto:</c>, <c>tel:</c>, or <c>urn:</c> reference.
    /// </summary>
    public static bool IsExternalOrSpecial(string target)
    {
        var lower = Lower(target);
        return lower.Contains("://", StringComparison.Ordinal)
            || lower.StartsWith("mailto:", StringComparison.Ordinal)
            || lower.StartsWith("tel:", StringComparison.Ordinal)
            || lower.StartsWith("urn:", StringComparison.Ordinal);
    }

    /// <summary>
    /// Reports whether <paramref name="value"/> is a GitHub issue or pull request URL; see
    /// <see cref="IssueReferenceRules.IsGitHubIssueOrPullRequestUrl"/>.
    /// </summary>
    public static bool IsGitHubIssueOrPullRequestUrl(string value) => IssueReferenceRules.IsGitHubIssueOrPullRequestUrl(value);

    /// <summary>
    /// Decodes percent-escapes as <c>urllib.parse.unquote</c> does: runs of <c>%XX</c> decode as UTF-8, invalid
    /// sequences become U+FFFD, and a <c>%</c> without two hexadecimal digits stays as it is.
    /// </summary>
    public static string Unquote(string value) =>
        value.Contains('%', StringComparison.Ordinal)
            ? PercentEscapesPattern().Replace(value, static match => Encoding.UTF8.GetString(Convert.FromHexString(match.Value.Replace("%", string.Empty, StringComparison.Ordinal))))
            : value;

    /// <summary>
    /// Lowercases as Python's <c>str.lower</c> does, including the two-character lowercase of U+0130.
    /// </summary>
    public static string Lower(string value) => MarkdownHeadings.Lower(value);

    /// <summary>
    /// Returns the suffix of the last path component as <c>pathlib</c> does: from its last <c>.</c>, unless that dot
    /// starts or ends the name.
    /// </summary>
    public static string Suffix(string path)
    {
        var name = Path.GetFileName(path);
        var dot = name.LastIndexOf('.', StringComparison.Ordinal);
        return dot > 0 && dot < name.Length - 1 ? name[dot..] : string.Empty;
    }

    private static string TrimSpace(string value) => PythonText.TrimTrailing(PythonText.TrimLeading(value, PythonText.IsSpace), PythonText.IsSpace);

    private static IEnumerable<string> SplitSpace(string value) => PythonText.SplitSpace(value);

    [GeneratedRegex(@"\A[" + Space + @"]{0,3}\[[^\]]+\]:[" + Space + "]+([^" + Space + "]+)")]
    private static partial Regex ReferenceDefinitionPattern();

    [GeneratedRegex("<([^<>\"]+)>")]
    private static partial Regex AutolinkPattern();

    [GeneratedRegex("(?:%[0-9a-fA-F]{2})+")]
    private static partial Regex PercentEscapesPattern();
}
