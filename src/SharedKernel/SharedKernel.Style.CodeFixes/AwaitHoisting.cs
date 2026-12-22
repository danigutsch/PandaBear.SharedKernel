using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Decides whether an <c>await</c> can move in front of its statement.</summary>
internal static class AwaitHoisting
{
    /// <summary>Returns the statement that awaits before it does anything else, or <see langword="null"/>.</summary>
    /// <param name="awaited">The await to move.</param>
    internal static StatementSyntax? StatementEvaluatingFirst(AwaitExpressionSyntax awaited)
    {
        SyntaxNode current = awaited;
        foreach (var parent in awaited.Ancestors())
        {
            if (parent is StatementSyntax statement)
            {
                return statement is LocalDeclarationStatementSyntax or ExpressionStatementSyntax or ReturnStatementSyntax
                    or ThrowStatementSyntax or CommonForEachStatementSyntax or IfStatementSyntax or SwitchStatementSyntax or YieldStatementSyntax
                    && statement.Parent is BlockSyntax or SwitchSectionSyntax
                    ? statement
                    : null;
            }

            if (!RunsFirst(current, parent))
            {
                return null;
            }

            current = parent;
        }

        return null;
    }

    private static bool RunsFirst(SyntaxNode child, SyntaxNode parent) => parent switch
    {
        ExpressionSyntax expression => RunsFirstInExpression(child, expression),
        ArrowExpressionClauseSyntax => false,
        ArgumentListSyntax list => list.Arguments.TakeWhile(argument => argument != child).All(static argument => IsInert(argument.Expression)),
        VariableDeclarationSyntax declaration => child == declaration.Variables[0],
        ArgumentSyntax or BracketedArgumentListSyntax or VariableDeclaratorSyntax or EqualsValueClauseSyntax or InterpolationSyntax => true,
        _ => false,
    };

    private static bool RunsFirstInExpression(SyntaxNode child, ExpressionSyntax parent) => parent switch
    {
        AnonymousFunctionExpressionSyntax => false,
        BinaryExpressionSyntax binary => child == binary.Left || (IsInert(binary.Left) && !IsShortCircuit(binary)),
        ConditionalExpressionSyntax conditional => child == conditional.Condition,
        ConditionalAccessExpressionSyntax access => child == access.Expression,
        AssignmentExpressionSyntax assignment => child == assignment.Right && assignment.Left is IdentifierNameSyntax or DeclarationExpressionSyntax
            && !assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression),
        InvocationExpressionSyntax invocation => child == invocation.Expression || IsInert(invocation.Expression),
        ElementAccessExpressionSyntax element => child == element.Expression || IsInert(element.Expression),
        _ => true,
    };

    private static bool IsShortCircuit(BinaryExpressionSyntax binary) =>
        binary.IsKind(SyntaxKind.LogicalAndExpression)
        || binary.IsKind(SyntaxKind.LogicalOrExpression)
        || binary.IsKind(SyntaxKind.CoalesceExpression);

    private static bool IsInert(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax or IdentifierNameSyntax or ThisExpressionSyntax or PredefinedTypeSyntax or TypeOfExpressionSyntax => true,
        MemberAccessExpressionSyntax member => IsInert(member.Expression),
        _ => false,
    };
}
