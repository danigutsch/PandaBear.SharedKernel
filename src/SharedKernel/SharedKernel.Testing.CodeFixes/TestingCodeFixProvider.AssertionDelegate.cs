using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Simplification;

namespace SharedKernel.Testing.CodeFixes;

public sealed partial class TestingCodeFixProvider
{
    // The assertion statement directly follows the declaration, so the comments of the declaration move to it.
    private static SyntaxNode InlineDelegate(
        SyntaxNode root,
        InvocationExpressionSyntax invocation,
        LocalDeclarationStatementSyntax declaration,
        InvocationExpressionSyntax replacement)
    {
        var assertion = invocation.FirstAncestorOrSelf<StatementSyntax>()!;
        var inlined = assertion.ReplaceNode(invocation, replacement.WithAdditionalAnnotations(Formatter.Annotation, Simplifier.Annotation));
        var leading = declaration.GetLeadingTrivia();
        while (leading.Count > 0 && leading.Last().IsKind(SyntaxKind.WhitespaceTrivia))
        {
            leading = leading.RemoveAt(leading.Count - 1);
        }

        var trailing = declaration.GetTrailingTrivia();
        if (trailing.Any(static trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)))
        {
            leading = declaration.GetLeadingTrivia().AddRange(trailing.SkipWhile(static trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)));
        }

        inlined = inlined.WithLeadingTrivia(leading.AddRange(assertion.GetLeadingTrivia()));
        var tracked = root.TrackNodes(assertion, declaration);
        var updated = tracked.ReplaceNode(tracked.GetCurrentNode(assertion)!, inlined);
        return updated.RemoveNode(updated.GetCurrentNode(declaration)!, SyntaxRemoveOptions.KeepNoTrivia)!;
    }
}
