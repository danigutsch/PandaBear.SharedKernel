using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Rewrites the return statements of one function body for an async function, leaving nested functions unchanged.</summary>
/// <param name="awaited">Rewrites each returned expression.</param>
/// <param name="body">The block body of the function.</param>
internal sealed class ReturnedTaskAwaiter(AwaitedExpression awaited, BlockSyntax body) : CSharpSyntaxRewriter
{
    /// <inheritdoc />
    public override SyntaxNode? VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node) => node;

    /// <inheritdoc />
    public override SyntaxNode? VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node) => node;

    /// <inheritdoc />
    public override SyntaxNode? VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax node) => node;

    /// <inheritdoc />
    public override SyntaxNode? VisitLocalFunctionStatement(LocalFunctionStatementSyntax node) => node;

    /// <inheritdoc />
    public override SyntaxNode? VisitBlock(BlockSyntax node) =>
        node.WithStatements(SyntaxFactory.List(node.Statements.SelectMany(Expand)));

    /// <inheritdoc />
    public override SyntaxNode? VisitSwitchSection(SwitchSectionSyntax node) =>
        node.WithStatements(SyntaxFactory.List(node.Statements.SelectMany(Expand)));

    /// <inheritdoc />
    public override SyntaxNode? VisitReturnStatement(ReturnStatementSyntax node)
    {
        // Reached only for a return that is the embedded statement of an if, else, or loop without braces.
        if (node.Expression is null)
        {
            return node;
        }

        var statements = Rewrite(node).ToList();
        return statements.Count == 1
            ? statements[0]
            : SyntaxFactory.Block(statements.Select(static statement => statement.WithoutTrivia().WithLeadingTrivia(SyntaxFactory.Space)))
                .WithCloseBraceToken(SyntaxFactory.Token(SyntaxKind.CloseBraceToken).WithLeadingTrivia(SyntaxFactory.Space))
                .WithTriviaFrom(node);
    }

    private IEnumerable<StatementSyntax> Expand(StatementSyntax statement) =>
        statement is ReturnStatementSyntax { Expression: not null } returned ? Rewrite(returned) : [(StatementSyntax)Visit(statement)!];

    private IEnumerable<StatementSyntax> Rewrite(ReturnStatementSyntax returned)
    {
        var expression = returned.Expression!;
        if (awaited.HasResult)
        {
            return [returned.WithExpression(awaited.Value(expression))];
        }

        if (awaited.IsCompletedWithoutResult(expression))
        {
            return IsRedundantFinalReturn(returned) ? [] : [PlainReturn(returned).WithTriviaFrom(returned)];
        }

        var awaitStatement = SyntaxFactory.ExpressionStatement(awaited.Await(expression).WithoutTrivia(), returned.SemicolonToken)
            .WithLeadingTrivia(returned.GetLeadingTrivia());
        if (IsTail(returned))
        {
            return [awaitStatement];
        }

        var trailing = returned.GetTrailingTrivia();
        var lineEnd = trailing.FirstOrDefault(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia));
        var leading = returned.GetLeadingTrivia();
        var indentation = leading.Count > 0 ? leading[leading.Count - 1] : default;
        return
        [
            awaitStatement.WithTrailingTrivia(lineEnd.IsKind(SyntaxKind.EndOfLineTrivia) ? lineEnd : SyntaxFactory.Space),
            PlainReturn(returned)
                .WithLeadingTrivia(indentation.IsKind(SyntaxKind.WhitespaceTrivia) ? SyntaxFactory.TriviaList(indentation) : default)
                .WithTrailingTrivia(trailing),
        ];
    }

    private static ReturnStatementSyntax PlainReturn(ReturnStatementSyntax returned) =>
        SyntaxFactory.ReturnStatement(SyntaxFactory.Token(SyntaxKind.ReturnKeyword), null, returned.SemicolonToken.WithoutTrivia());

    private bool IsRedundantFinalReturn(ReturnStatementSyntax returned) =>
        returned.Parent == body
        && body.Statements.Count > 1
        && body.Statements[body.Statements.Count - 1] == returned
        && returned.GetLeadingTrivia().Concat(returned.GetTrailingTrivia())
            .All(static trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia) || trivia.IsKind(SyntaxKind.EndOfLineTrivia));

    /// <summary>Returns true when control leaves the function after the statement, so no return has to follow the await.</summary>
    private bool IsTail(StatementSyntax statement)
    {
        SyntaxNode node = statement;
        while (true)
        {
            switch (node.Parent)
            {
                case BlockSyntax block when block.Statements[block.Statements.Count - 1] != node:
                    return false;
                case BlockSyntax block when block == body:
                    return true;
                case BlockSyntax or IfStatementSyntax or UsingStatementSyntax or TryStatementSyntax:
                    node = node.Parent;
                    break;
                case ElseClauseSyntax or CatchClauseSyntax:
                    node = node.Parent.Parent!;
                    break;
                default:
                    return false;
            }
        }
    }
}
