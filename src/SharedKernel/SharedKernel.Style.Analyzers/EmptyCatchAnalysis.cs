using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports an empty catch block without a comment that explains why the exception is ignored (SKSTYLE023).</summary>
internal static class EmptyCatchAnalysis
{
    /// <summary>The SKSTYLE023 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.EmptyCatchJustification,
        title: "Explain an empty catch block",
        messageFormat: "Explain in a comment inside this empty catch block why the exception is ignored: {0}",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An empty catch block discards an exception without a trace. A comment inside the block, or after its closing brace on the same line, must say why that is correct. The comment must reach a configurable minimum length and must not be a placeholder.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle023");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context) =>
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.CatchClause);

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var catchClause = (CatchClauseSyntax)context.Node;
        if (catchClause.Block.Statements.Count != 0)
        {
            return;
        }

        var policy = JustificationPolicy.For(context.Options.AnalyzerConfigOptionsProvider, context.Node.SyntaxTree);
        var comment = EmptyCatchComment(catchClause.Block);
        var rejection = comment.Length == 0
            ? "it has no comment"
            : policy.Reject(comment);
        if (rejection is null && comment.Length < policy.EmptyCatchMinimumLength)
        {
            rejection = $"the comment is shorter than {policy.EmptyCatchMinimumLength} characters";
        }

        if (rejection is not null)
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, catchClause.CatchKeyword.GetLocation(), rejection));
        }
    }

    private static string EmptyCatchComment(BlockSyntax block)
    {
        var text = new StringBuilder();
        var trailing = block.CloseBraceToken.TrailingTrivia.TakeWhile(static trivia => !trivia.IsKind(SyntaxKind.EndOfLineTrivia));
        foreach (var trivia in block.OpenBraceToken.TrailingTrivia.Concat(block.CloseBraceToken.LeadingTrivia).Concat(trailing))
        {
            if (JustificationPolicy.CommentText(trivia) is { Length: > 0 } comment)
            {
                _ = text.Append(text.Length == 0 ? string.Empty : " ").Append(comment);
            }
        }

        return text.ToString();
    }
}
