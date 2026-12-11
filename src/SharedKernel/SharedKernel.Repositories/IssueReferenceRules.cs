using System.Text.RegularExpressions;

namespace SharedKernel.Repositories;

/// <summary>
/// Finds issue and pull request references in a line of text, for <c>verify-links</c> and <c>verify-references</c>.
/// A reference is a GitHub issue or pull request URL, an issue, pull request, or merge request URL of another forge, a
/// repository-relative <c>issues/&lt;n&gt;</c> or <c>pull/&lt;n&gt;</c> path, or a bare reference: a number after
/// <c>#</c>, <c>GH-</c>, <c>PR-</c>, <c>issue-</c>, an <c>owner/name#</c> or <c>name#</c> prefix, or the word issue,
/// pull request, merge request, epic, PR, or MR. Values that only look like references are not: URLs other than those
/// above, hexadecimal colors, character references such as <c>&amp;#60;</c>, standard names such as <c>UAX #15</c> and
/// <c>PKCS#12</c>, string literals and code spans that hold only the number, path segments, file names, and JSON keys.
/// </summary>
internal static partial class IssueReferenceRules
{
    /// <summary>The finding for a direct GitHub issue or pull request URL.</summary>
    public const string GitHubIssueOrPullRequestUrl =
        "direct GitHub issue/PR link is not allowed; summarize durable context or link a maintained doc instead";

    /// <summary>The finding for a direct issue, pull request, or merge request URL of a forge other than GitHub.</summary>
    public const string ForgeIssueOrPullRequestUrl =
        "direct issue/PR link is not allowed; summarize durable context or link a maintained doc instead";

    /// <summary>The finding for a repository-relative <c>issues/&lt;n&gt;</c> or <c>pull/&lt;n&gt;</c> path.</summary>
    public const string RepositoryRelativeIssueOrPullRequest =
        "repo-relative issue/PR link is not allowed; summarize durable context or link a maintained doc instead";

    /// <summary>The finding for a bare issue or pull request reference.</summary>
    public const string BareIssueOrPullRequestReference =
        "bare issue/PR reference is not allowed; summarize durable context or link a maintained doc instead";

    private const string Space = PythonText.Space;
    private const string Boundary = PythonText.Boundary;
    private const string HexColor = "#(?:[0-9a-f]{8}|[0-9a-f]{6}|[0-9a-f]{3,4})(?![0-9a-z])";
    private static readonly char[] TokenTrim = [.. "<>()[]{}\"'`.,;"];
    private static readonly string[] IssuePathSegments = ["issues", "pull", "pulls", "merge_requests", "pull-requests"];

    /// <summary>
    /// Returns the findings of <paramref name="line"/>, each kind at most once, in the order URL, repository-relative
    /// path, bare reference.
    /// </summary>
    public static IEnumerable<string> Findings(string line, ReferenceSyntax syntax)
    {
        var tokens = PythonText.SplitSpace(line).Select(static token => token.Trim(TokenTrim)).ToArray();
        if (tokens.Any(IsGitHubIssueOrPullRequestUrl))
        {
            yield return GitHubIssueOrPullRequestUrl;
        }

        if (tokens.Any(IsForgeIssueOrPullRequestUrl))
        {
            yield return ForgeIssueOrPullRequestUrl;
        }

        if (RepositoryRelativeIssueOrPullRequestPattern().IsMatch(line))
        {
            yield return RepositoryRelativeIssueOrPullRequest;
        }

        var text = WithoutLookalikes(line, syntax);
        if (IssueOrPullRequestIdentifierPattern().IsMatch(text)
            || BareIssueOrPullRequestPattern().IsMatch(text)
            || NamedReferencePattern().IsMatch(text)
            || ProseReferencePattern().IsMatch(text))
        {
            yield return BareIssueOrPullRequestReference;
        }
    }

    /// <summary>
    /// Reports whether <paramref name="value"/> parses, as <c>urllib.parse.urlparse</c> parses it, to an
    /// <c>http</c> or <c>https</c> URL on <c>github.com</c> whose path names an issue or pull request number.
    /// </summary>
    public static bool IsGitHubIssueOrPullRequestUrl(string value)
    {
        var url = PythonText.TrimLeading(value, static character => character <= ' ').Replace("\t", string.Empty, StringComparison.Ordinal)
            .Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
        var colon = url.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0
            || !char.IsAsciiLetter(url[0])
            || !url[..colon].All(static character => char.IsAsciiLetterOrDigit(character) || character is '+' or '-' or '.')
            || !(url[..colon].Equals("http", StringComparison.OrdinalIgnoreCase) || url[..colon].Equals("https", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        url = url[(colon + 1)..];
        if (!url.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        var netlocEnd = url.IndexOfAny(['/', '?', '#'], 2);
        netlocEnd = netlocEnd < 0 ? url.Length : netlocEnd;
        if (url[2..netlocEnd] != "github.com")
        {
            return false;
        }

        var path = url[netlocEnd..];
        path = path.Split('#', 2)[0].Split('?', 2)[0];
        var parameters = path.IndexOf(';', Math.Max(path.LastIndexOf('/', StringComparison.Ordinal), 0), StringComparison.Ordinal);
        path = parameters < 0 ? path : path[..parameters];
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 4 && parts[2] is "issues" or "pull" && PythonText.IsDigits(parts[3]);
    }

    /// <summary>
    /// Reports whether <paramref name="value"/> is an absolute <c>http</c> or <c>https</c> URL on a host other than
    /// <c>github.com</c> whose path holds an <c>issues</c>, <c>pull</c>, <c>pulls</c>, <c>merge_requests</c>, or
    /// <c>pull-requests</c> segment followed by a number, as the issue, pull request, and merge request URLs of GitLab,
    /// Forgejo, Gitea, and Bitbucket do.
    /// </summary>
    public static bool IsForgeIssueOrPullRequestUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var url)
            || url.Scheme is not ("http" or "https")
            || url.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var segments = url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < segments.Length - 1; index++)
        {
            if (IssuePathSegments.Contains(segments[index], StringComparer.Ordinal) && segments[index + 1].All(char.IsAsciiDigit))
            {
                return true;
            }
        }

        return false;
    }

    // The URL, color, and standard-name rules that verify-links has always applied remove their text; the others leave
    // a space, so that what remains cannot join into a new reference.
    private static string WithoutLookalikes(string line, ReferenceSyntax syntax)
    {
        var text = ExternalUrlPattern().Replace(line, string.Empty);
        text = ColorValuePattern().Replace(text, string.Empty);
        text = NonTrackerNumericHashPattern().Replace(text, string.Empty);
        text = CssFunctionPattern().Replace(text, static match => HexColorPattern().Replace(match.Value, " "));
        if (syntax == ReferenceSyntax.Css)
        {
            text = CssDeclarationPattern().Replace(text, static match => HexColorPattern().Replace(match.Value, " "));
        }

        text = LiteralNumberPattern().Replace(text, " ");
        text = CharacterReferencePattern().Replace(text, " ");
        text = PathSegmentPattern().Replace(text, " ");
        text = FileNamePattern().Replace(text, " ");
        return JsonKeyPattern().Replace(text, " ");
    }

    [GeneratedRegex(@"(?:\A|[" + Space + @"(`])(?:\.{0,2}/)*(?:issues|pull)/\d+" + Boundary)]
    private static partial Regex RepositoryRelativeIssueOrPullRequestPattern();

    [GeneratedRegex("(?:" + Boundary + @"(?:GH|PR)-\d+" + Boundary + "|" + Boundary + @"issue-\d+" + Boundary + "|" + Boundary + @"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+#\d+" + Boundary + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IssueOrPullRequestIdentifierPattern();

    [GeneratedRegex(@"(?<![A-Za-z0-9])#\d+" + Boundary)]
    private static partial Regex BareIssueOrPullRequestPattern();

    // A repository name and "#" before a number of two or more digits. A single digit, as in "key#2", is a suffix, and
    // a following "-" and letter make the number start a heading anchor.
    [GeneratedRegex(@"[A-Za-z][A-Za-z0-9_.-]*#\d{2,}" + Boundary + @"(?!-\p{L})")]
    private static partial Regex NamedReferencePattern();

    [GeneratedRegex(Boundary + @"(?:(?i:issues?|pull[ ]requests?|merge[ ]requests?|epics?)|PRs?|MRs?)[" + Space + @"]+#?\d+" + Boundary, RegexOptions.CultureInvariant)]
    private static partial Regex ProseReferencePattern();

    [GeneratedRegex(Boundary + "[a-z][a-z0-9+.-]*://[^" + Space + "<>()`]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExternalUrlPattern();

    [GeneratedRegex(Boundary + "(?:fill|stroke|color|background(?:-color)?|border(?:-color)?)[" + Space + "]*[:=][" + Space + "]*#[0-9a-f]{3,8}" + Boundary, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ColorValuePattern();

    [GeneratedRegex(Boundary + "(?:Unicode Standard Annex|Unicode Technical Standard|Unicode Technical Report|UAX|UTS|UTR)[" + Space + @"]+#\d+" + Boundary
        + "|" + Boundary + "PKCS[" + Space + @"]*#\d+" + Boundary + "|" + Boundary + @"[CF]#\d+" + Boundary, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NonTrackerNumericHashPattern();

    // The arguments of a CSS function that takes colors, up to the first parenthesis, as in "light-dark(#ffffff, #111827)".
    [GeneratedRegex(Boundary + @"(?:light-dark|rgba?|hsla?|color-mix|var|(?:repeating-)?(?:linear|radial|conic)-gradient|drop-shadow)\([^()]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CssFunctionPattern();

    // A declaration of a style sheet line: a property name, a colon, and the value up to ";", "{", or "}".
    [GeneratedRegex(@"\A[" + Space + @"]*-{0,2}[A-Za-z][A-Za-z0-9_-]*[" + Space + "]*:[^;{}]*", RegexOptions.CultureInvariant)]
    private static partial Regex CssDeclarationPattern();

    [GeneratedRegex(HexColor, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HexColorPattern();

    // A string literal or code span that holds only a number after "#", as in "#2", "#000000", `#2`, or <c>#2</c>: a
    // value such as a suffix or a color, not a citation.
    [GeneratedRegex(@"(\\?[""'`])[ \t]*#\d+(?:[ \t]+\d+)*[ \t]*\1|<(c|code)>#\d+</\2>", RegexOptions.CultureInvariant)]
    private static partial Regex LiteralNumberPattern();

    // A decimal character reference, as in "&#60;" or Mermaid's "#60;", right after a character or reference that it
    // escapes into.
    [GeneratedRegex(@"(?<=[&""'\p{L}\p{N};])#\d+;")]
    private static partial Regex CharacterReferencePattern();

    // A path segment such as the array index in "items/#0/name".
    [GeneratedRegex(@"(?<=/)#\d+|#\d+(?=/)")]
    private static partial Regex PathSegmentPattern();

    // A file name such as "photo #1.jpg".
    [GeneratedRegex(@"#\d+(?=\.\p{L})")]
    private static partial Regex FileNamePattern();

    // A JSON or YAML key such as "#1": in a map keyed by position.
    [GeneratedRegex(@"[""']#\d+[""'](?=[" + Space + "]*:)")]
    private static partial Regex JsonKeyPattern();
}
