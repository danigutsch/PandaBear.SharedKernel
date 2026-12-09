using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Builds the <see langword="await"/> expression the SKSTYLE021 fix puts in place of a returned task.</summary>
internal static class AwaitSyntax
{
    /// <summary>Returns <c>await operand</c>, parenthesizing a compound operand and appending <c>ConfigureAwait(false)</c> on request.</summary>
    public static AwaitExpressionSyntax Create(ExpressionSyntax operand, bool configureAwait)
    {
        if (!IsPrimary(operand))
        {
            operand = SyntaxFactory.ParenthesizedExpression(operand);
        }

        if (configureAwait)
        {
            operand = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, operand, SyntaxFactory.IdentifierName("ConfigureAwait")),
                SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(
                    SyntaxFactory.Argument(SyntaxFactory.LiteralExpression(SyntaxKind.FalseLiteralExpression)))));
        }

        return SyntaxFactory.AwaitExpression(SyntaxFactory.Token(SyntaxKind.AwaitKeyword).WithTrailingTrivia(SyntaxFactory.Space), operand);
    }

    private static bool IsPrimary(ExpressionSyntax expression) =>
        expression is InvocationExpressionSyntax or MemberAccessExpressionSyntax or SimpleNameSyntax or ElementAccessExpressionSyntax
            or ObjectCreationExpressionSyntax or ParenthesizedExpressionSyntax or ThisExpressionSyntax;
}
