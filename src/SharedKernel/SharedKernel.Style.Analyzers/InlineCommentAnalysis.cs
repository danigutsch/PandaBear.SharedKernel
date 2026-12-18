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

    private static readonly ImmutableHashSet<string> DefaultAllowedTexts =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "Arrange", "Act", "Assert");

    private static readonly string[] LanguageHintPrefixes = ["lang=", "language="];

    /// <summary>The SKSTYLE031 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.InlineComment,
        title: "Do not comment inside a body",
        messageFormat: "Remove this comment, name the code so that it needs none, or move the reason to the member's XML documentation",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: false,
        description: "A comment inside a body tends to restate the code or to rot when the code changes. Express the intent in names, and put a reason that code cannot carry (a workaround, a decision) in the remarks of the member's XML documentation. A block of consecutive comment lines is reported once. Not reported: documentation comments, comments outside bodies, the Arrange, Act and Assert markers of a test, a comment that explains an empty catch block (SKSTYLE023), language hints such as 'lang=regex', and generated code.",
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
        int? previousLine = null;
        foreach (var trivia in root.DescendantTrivia())
        {
            if (!trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) && !trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
            {
                continue;
            }

            if (!IsInsideBody(trivia))
            {
                previousLine = null;
                continue;
            }

            var firstLine = text.Lines.GetLineFromPosition(trivia.SpanStart).LineNumber;
            var continuesBlock = previousLine == firstLine - 1 && OccupiesItsLine(trivia, text);
            var lastLine = text.Lines.GetLineFromPosition(trivia.Span.End).LineNumber;
            if (JustificationPolicy.CommentText(trivia) is { Length: 0 })
            {
                previousLine = continuesBlock ? lastLine : null;
                continue;
            }

            if (IsExempt(trivia, allowed))
            {
                previousLine = null;
                continue;
            }

            previousLine = lastLine;
            if (!continuesBlock)
            {
                context.ReportWrittenCode(Diagnostic.Create(Rule, trivia.GetLocation()));
            }
        }
    }

    private static bool IsInsideBody(SyntaxTrivia trivia)
    {
        for (var node = trivia.Token.Parent; node is not null; node = node.Parent)
        {
            if (node is BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax or GlobalStatementSyntax
                && node.Span.Contains(trivia.Span))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsExempt(SyntaxTrivia trivia, ImmutableHashSet<string> allowed)
    {
        var comment = JustificationPolicy.CommentText(trivia) ?? string.Empty;
        return allowed.Contains(comment)
            || LanguageHintPrefixes.Any(prefix => comment.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            || ExplainsEmptyCatch(trivia);
    }

    private static bool ExplainsEmptyCatch(SyntaxTrivia trivia) =>
        trivia.Token.Parent is BlockSyntax { Parent: CatchClauseSyntax, Statements.Count: 0 } block
        && (trivia.Token == block.OpenBraceToken || trivia.Token == block.CloseBraceToken);

    private static bool OccupiesItsLine(SyntaxTrivia trivia, SourceText text)
    {
        var line = text.Lines.GetLineFromPosition(trivia.SpanStart);
        return text.ToString(TextSpan.FromBounds(line.Start, trivia.SpanStart)).All(char.IsWhiteSpace);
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
}
