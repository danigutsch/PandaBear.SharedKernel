using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Reports a <c>//</c> or <c>/* */</c> comment inside a member body, an accessor, an expression body, an initializer or a
/// top-level statement (SKSTYLE031), where the comment usually restates the code that it sits beside.
/// </summary>
internal static class InlineCommentAnalysis
{
    /// <summary>The <c>.editorconfig</c> key that replaces the list of allowed comment texts; entries are separated by commas.</summary>
    internal const string AllowedTextsKey = "sharedkernel_style_inline_comment_allowed";

    /// <summary>The <c>.editorconfig</c> key that replaces the list of prefixes that justify a comment; entries are separated by commas.</summary>
    internal const string JustifyingPrefixesKey = "sharedkernel_style_inline_comment_prefixes";

    private static readonly ImmutableArray<string> DefaultJustifyingPrefixes = ["WHY", "WORKAROUND"];

    private static readonly ImmutableHashSet<string> DefaultAllowedTexts =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "Arrange", "Act", "Assert");

    private static readonly string[] LanguageHintPrefixes = ["lang=", "language="];

    /// <summary>The SKSTYLE031 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.InlineComment,
        title: "Do not comment inside a body without a justifying prefix",
        messageFormat: "Remove this comment, name the code so that it needs none, or start it with 'WHY:' or 'WORKAROUND:' and the reason that code cannot carry",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: false,
        description: "A comment inside a body tends to restate the code or to rot when the code changes. Express the intent in names, and put a reason that code cannot carry (a workaround, a decision) in the remarks of the member's XML documentation. A comment that starts with a justifying prefix such as 'WHY:' or 'WORKAROUND:' followed by the reason is allowed, and so are the consecutive comment lines that continue it. A block of consecutive comment lines is reported once. Not reported: documentation comments, comments outside bodies, the Arrange, Act and Assert markers of a test (also combined as 'Act, Assert' or followed by a colon and a reason), a comment that explains an empty catch block (SKSTYLE023), language hints such as 'lang=regex', and generated code.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle031");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context) =>
        context.RegisterSyntaxTreeAction(Analyze);

    private static void Analyze(SyntaxTreeAnalysisContext context)
    {
        var root = context.Tree.GetRoot(context.CancellationToken);
        var text = context.Tree.GetText(context.CancellationToken);
        var allowed = AllowedTexts(context.Options.AnalyzerConfigOptionsProvider, context.Tree);
        var prefixes = JustifyingPrefixes(context.Options.AnalyzerConfigOptionsProvider, context.Tree);
        var block = new CommentBlock();
        foreach (var trivia in root.DescendantTrivia())
        {
            if (!trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) && !trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
            {
                continue;
            }

            if (!IsInsideBody(trivia))
            {
                block.Reset();
                continue;
            }

            if (block.StartsReportedComment(trivia, text, allowed, prefixes))
            {
                context.ReportWrittenCode(Diagnostic.Create(Rule, trivia.GetLocation()));
            }
        }
    }

    private static bool IsInsideBody(SyntaxTrivia trivia)
    {
        for (var node = trivia.Token.Parent; node is not null; node = node.Parent)
        {
            if (node is BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax
                && node.Span.Contains(trivia.Span))
            {
                return true;
            }

            if (node is GlobalStatementSyntax && node.FullSpan.Contains(trivia.Span) && !IsFileHeader(trivia))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFileHeader(SyntaxTrivia trivia) =>
        trivia.Token.FullSpan.Start == 0 && trivia.SpanStart < trivia.Token.SpanStart;

    private static bool IsExempt(SyntaxTrivia trivia, ImmutableHashSet<string> allowed)
    {
        var comment = JustificationPolicy.CommentText(trivia) ?? string.Empty;
        return IsMarker(comment, allowed)
            || LanguageHintPrefixes.Any(prefix => comment.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            || ExplainsEmptyCatch(trivia);
    }

    // "Act, Assert" marks two phases at once, and "Act: …" adds what the act is for.
    private static bool IsMarker(string comment, ImmutableHashSet<string> allowed)
    {
        var colon = comment.IndexOf(':');
        var markers = colon > 0 && colon < comment.Length - 1 ? comment.Substring(0, colon) : comment;
        return markers.Split(',').All(marker => allowed.Contains(marker.Trim()));
    }

    private static bool IsJustified(SyntaxTrivia trivia, ImmutableArray<string> prefixes)
    {
        var comment = JustificationPolicy.CommentText(trivia) ?? string.Empty;
        foreach (var prefix in prefixes)
        {
            if (comment.Length > prefix.Length + 1
                && comment.StartsWith(prefix, StringComparison.Ordinal)
                && comment[prefix.Length] == ':'
                && comment.Substring(prefix.Length + 1).Trim().Length > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ExplainsEmptyCatch(SyntaxTrivia trivia) =>
        trivia.Token.Parent is BlockSyntax { Parent: CatchClauseSyntax, Statements.Count: 0 } block
        && (trivia.Token == block.OpenBraceToken || trivia.Token == block.CloseBraceToken);

    private static bool OccupiesItsLine(SyntaxTrivia trivia, SourceText text)
    {
        var line = text.Lines.GetLineFromPosition(trivia.SpanStart);
        return text.ToString(TextSpan.FromBounds(line.Start, trivia.SpanStart)).All(char.IsWhiteSpace);
    }

    private static ImmutableArray<string> JustifyingPrefixes(AnalyzerConfigOptionsProvider provider, SyntaxTree tree)
    {
        if (!provider.GetOptions(tree).TryGetValue(JustifyingPrefixesKey, out var configured)
            && !provider.GlobalOptions.TryGetValue(JustifyingPrefixesKey, out configured))
        {
            return DefaultJustifyingPrefixes;
        }

        return [.. configured.Split([','], StringSplitOptions.RemoveEmptyEntries)
            .Select(static entry => entry.Trim().TrimEnd(':'))
            .Where(static entry => entry.Length > 0)];
    }

    private static ImmutableHashSet<string> AllowedTexts(AnalyzerConfigOptionsProvider provider, SyntaxTree tree)
    {
        if (!provider.GetOptions(tree).TryGetValue(AllowedTextsKey, out var configured)
            && !provider.GlobalOptions.TryGetValue(AllowedTextsKey, out configured))
        {
            return DefaultAllowedTexts;
        }

        return configured.Split([','], StringSplitOptions.RemoveEmptyEntries)
            .Select(static entry => entry.Trim())
            .Where(static entry => entry.Length > 0)
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Follows the consecutive comment lines of a body, so that a block is reported once and a justified block stays allowed.</summary>
    private sealed class CommentBlock
    {
        private int? previousLine;
        private bool previousJustified;

        internal void Reset()
        {
            previousLine = null;
            previousJustified = false;
        }

        internal bool StartsReportedComment(
            SyntaxTrivia trivia, SourceText text, ImmutableHashSet<string> allowed, ImmutableArray<string> prefixes)
        {
            var firstLine = text.Lines.GetLineFromPosition(trivia.SpanStart).LineNumber;
            var continuesBlock = previousLine == firstLine - 1 && OccupiesItsLine(trivia, text);
            var lastLine = text.Lines.GetLineFromPosition(trivia.Span.End).LineNumber;
            if (JustificationPolicy.CommentText(trivia) is { Length: 0 })
            {
                previousLine = continuesBlock ? lastLine : null;
                previousJustified = previousJustified && continuesBlock;
                return false;
            }

            if (IsJustified(trivia, prefixes) || (continuesBlock && previousJustified))
            {
                previousLine = lastLine;
                previousJustified = true;
                return false;
            }

            previousJustified = false;
            if (IsExempt(trivia, allowed))
            {
                previousLine = null;
                return false;
            }

            previousLine = lastLine;
            return !continuesBlock;
        }
    }
}
