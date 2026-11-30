using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.Analyzers;

/// <summary>Measures nesting-weighted control flow in one routine.</summary>
internal static class CognitiveComplexity
{
    /// <summary>Returns each contributing token and its nesting-weighted cost.</summary>
    internal static ImmutableArray<(Location Location, int Cost)> Measure(BaseMethodDeclarationSyntax routine)
    {
        var result = ImmutableArray.CreateBuilder<(Location, int)>();
        var body = (SyntaxNode?)routine.Body ?? routine.ExpressionBody;
        if (body is not null)
        {
            Visit(body, 0);
        }

        return result.ToImmutable();

        void Visit(SyntaxNode node, int depth)
        {
            if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
            {
                return;
            }

            var token = node switch
            {
                IfStatementSyntax statement => statement.IfKeyword,
                ForStatementSyntax statement => statement.ForKeyword,
                CommonForEachStatementSyntax statement => statement.ForEachKeyword,
                WhileStatementSyntax statement => statement.WhileKeyword,
                DoStatementSyntax statement => statement.DoKeyword,
                CatchClauseSyntax clause => clause.CatchKeyword,
                ConditionalExpressionSyntax expression => expression.QuestionToken,
                SwitchStatementSyntax statement => statement.SwitchKeyword,
                SwitchExpressionSyntax expression => expression.SwitchKeyword,
                _ => default
            };

            if (token.RawKind != 0)
            {
                result.Add((token.GetLocation(), depth + 1));
            }
            else if (node is ElseClauseSyntax { Statement: not IfStatementSyntax } alternative)
            {
                result.Add((alternative.ElseKeyword.GetLocation(), 1));
            }

            foreach (var child in node.ChildNodes())
            {
                var deeper = token.RawKind != 0 && child is not ElseClauseSyntax;
                var elseBody = node is ElseClauseSyntax && child is not IfStatementSyntax;
                Visit(child, depth + (deeper || elseBody ? 1 : 0));
            }
        }
    }
}
