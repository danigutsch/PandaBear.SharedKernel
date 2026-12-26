using System.Text;
using SharedKernel.Markdown;

namespace SharedKernel.Repositories;

/// <summary>
/// Reduces the Markdown of a pull request description to what its author states: the text outside fenced code blocks,
/// block quotes, HTML comments and code spans. A description that explains a rule quotes its syntax, and quoting is not
/// stating.
/// </summary>
/// <remarks>
/// The scan errs towards removing. A line that directly follows a quoted line belongs to the quote, a fence or a comment
/// that never ends removes the rest, and a quote is recognized at any indentation. Indented code blocks and other HTML
/// stay.
/// </remarks>
internal static class PullRequestProse
{
    /// <summary>Stands for removed text and for a blank line, so that the words around them do not join into one phrase.</summary>
    private const char Removed = '|';

    private const string CommentStart = "<!--";
    private const string CommentEnd = "-->";

    /// <summary>Returns the prose of <paramref name="markdown"/>, with <c>|</c> in place of each removed part and blank line.</summary>
    /// <param name="markdown">The description.</param>
    public static string Read(string markdown)
    {
        var lines = markdown.ReplaceLineEndings("\n").Split('\n');
        var prose = WithoutSpansAndComments(string.Join('\n', WithoutFencesAndQuotes(lines)));
        return string.Join('\n', prose.Split('\n').Select(static line => string.IsNullOrWhiteSpace(line) ? Removed.ToString() : line));
    }

    private static string[] WithoutFencesAndQuotes(string[] lines)
    {
        var kept = new string[lines.Length];
        Array.Fill(kept, string.Empty);
        var quoted = false;
        var previous = 0;
        foreach (var (number, line) in MarkdownHeadings.NonFencedLines(lines))
        {
            // WHY: a fenced block between two lines ends a quote, as a blank line does.
            var follows = number == previous + 1;
            previous = number;
            quoted = !string.IsNullOrWhiteSpace(line) && ((quoted && follows) || line.AsSpan().TrimStart().StartsWith('>'));
            if (!quoted)
            {
                kept[number - 1] = line;
            }
        }

        return kept;
    }

    private static string WithoutSpansAndComments(string text)
    {
        var prose = new StringBuilder(text.Length);
        var index = 0;
        while (index < text.Length)
        {
            var end = RemovedEnd(text, index);
            if (end > index)
            {
                prose.Append(Removed);
                index = end;
                continue;
            }

            // WHY: a backslash makes the next character literal, and a run of backticks without a partner is literal as a whole.
            var literal = text[index] switch
            {
                '\\' => Math.Min(2, text.Length - index),
                '`' => RunLength(text, index),
                _ => 1,
            };
            prose.Append(text, index, literal);
            index += literal;
        }

        return prose.ToString();
    }

    /// <summary>Returns the end of the comment or code span that starts at <paramref name="index"/>, or <paramref name="index"/> when none does.</summary>
    private static int RemovedEnd(string text, int index)
    {
        if (string.CompareOrdinal(text, index, CommentStart, 0, CommentStart.Length) == 0)
        {
            // WHY: the search starts inside the opening, because <!--> is a whole comment.
            var end = text.IndexOf(CommentEnd, index + 2, StringComparison.Ordinal);
            return end < 0 ? text.Length : end + CommentEnd.Length;
        }

        if (text[index] != '`')
        {
            return index;
        }

        var length = RunLength(text, index);
        var closing = ClosingRun(text, index + length, length);
        return closing < 0 ? index : closing + length;
    }

    /// <summary>Returns the start of the next run of exactly <paramref name="length"/> backticks in the paragraph, or -1.</summary>
    private static int ClosingRun(string text, int start, int length)
    {
        var index = start;
        while (index < text.Length)
        {
            if (text[index] == '\n' && IsBlankLine(text, index + 1))
            {
                return -1;
            }

            if (text[index] != '`')
            {
                index++;
                continue;
            }

            var run = RunLength(text, index);
            if (run == length)
            {
                return index;
            }

            index += run;
        }

        return -1;
    }

    private static bool IsBlankLine(string text, int start)
    {
        var rest = text.AsSpan(start);
        var end = rest.IndexOf('\n');
        return (end < 0 ? rest : rest[..end]).IsWhiteSpace();
    }

    private static int RunLength(string text, int start)
    {
        var end = start;
        while (end < text.Length && text[end] == '`')
        {
            end++;
        }

        return end - start;
    }
}
