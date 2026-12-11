using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Decides whether a justification text explains something, for the rules that require one: an empty catch comment
/// (SKSTYLE023), a suppression attribute's <c>Justification</c> (SKSTYLE024), and a pragma's trailing comment (SKSTYLE025).
/// </summary>
internal sealed class JustificationPolicy
{
    /// <summary>The <c>.editorconfig</c> key that replaces the placeholder list; entries are separated by semicolons.</summary>
    internal const string PlaceholdersKey = "sharedkernel_style_justification_placeholders";

    /// <summary>The <c>.editorconfig</c> key that sets the minimum length of the comment in an empty catch block.</summary>
    internal const string EmptyCatchMinimumLengthKey = "sharedkernel_style_empty_catch_comment_min_length";

    /// <summary>The minimum comment length in an empty catch block when the key is absent or invalid.</summary>
    internal const int DefaultEmptyCatchMinimumLength = 10;

    private static readonly ImmutableArray<string> DefaultPlaceholders =
        ["<Pending>", "Pending", "TODO", "TBD", "FIXME", "HACK", "N/A", "NA", "None", "Justification", "Ignore", "Ignored", "..."];

    private static readonly JustificationPolicy Default = new(DefaultPlaceholders, DefaultEmptyCatchMinimumLength);

    private readonly ImmutableHashSet<string> _placeholders;

    private JustificationPolicy(IEnumerable<string> placeholders, int emptyCatchMinimumLength)
    {
        _placeholders = placeholders.ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);
        EmptyCatchMinimumLength = emptyCatchMinimumLength;
    }

    /// <summary>Gets the minimum number of characters of comment text that an empty catch block needs.</summary>
    internal int EmptyCatchMinimumLength { get; }

    /// <summary>Reads the policy for a syntax tree, falling back to the global options and then to the defaults.</summary>
    /// <param name="provider">The analyzer configuration of the compilation.</param>
    /// <param name="tree">The tree whose options apply.</param>
    internal static JustificationPolicy For(AnalyzerConfigOptionsProvider provider, SyntaxTree tree)
    {
        var placeholders = Read(provider, tree, PlaceholdersKey);
        var minimumLength = Read(provider, tree, EmptyCatchMinimumLengthKey);
        if (placeholders is null && minimumLength is null)
        {
            return Default;
        }

        var parsedPlaceholders = placeholders is null
            ? DefaultPlaceholders
            : placeholders.Split([';'], StringSplitOptions.RemoveEmptyEntries).Select(static entry => entry.Trim()).Where(static entry => entry.Length > 0);
        var parsedLength = int.TryParse(minimumLength, NumberStyles.None, CultureInfo.InvariantCulture, out var length)
            ? length
            : DefaultEmptyCatchMinimumLength;
        return new JustificationPolicy(parsedPlaceholders, parsedLength);
    }

    /// <summary>Returns why the text does not justify anything, or <see langword="null"/> when it does.</summary>
    /// <param name="text">The justification text; <see langword="null"/> when there is none.</param>
    internal string? Reject(string? text)
    {
        if (text is null)
        {
            return "it has none";
        }

        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return "it is empty";
        }

        return _placeholders.Contains(trimmed) || _placeholders.Contains(trimmed.TrimEnd('.', ':', '!'))
            ? $"'{trimmed}' is a placeholder"
            : null;
    }

    /// <summary>Returns the text of a comment without its <c>//</c> or <c>/* */</c> markers, or <see langword="null"/> when the trivia is no comment.</summary>
    /// <param name="trivia">The trivia to read.</param>
    internal static string? CommentText(SyntaxTrivia trivia)
    {
        var text = trivia.ToString();
        if (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia))
        {
            return text.Substring(2).Trim();
        }

        if (trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
        {
            var end = text.EndsWith("*/", StringComparison.Ordinal) ? text.Length - 2 : text.Length;
            return string.Join(" ", text.Substring(2, Math.Max(0, end - 2))
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(static line => line.Trim().TrimStart('*').Trim())
                .Where(static line => line.Length > 0));
        }

        return null;
    }

    private static string? Read(AnalyzerConfigOptionsProvider provider, SyntaxTree tree, string key) =>
        provider.GetOptions(tree).TryGetValue(key, out var value) || provider.GlobalOptions.TryGetValue(key, out value)
            ? value
            : null;
}
