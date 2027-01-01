using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.CodeMetrics;

/// <summary>Measures a method, constructor, destructor or operator.</summary>
internal static class RoutineMeasurement
{
    /// <summary>Returns the report row of a routine.</summary>
    /// <param name="source">The source of the project.</param>
    /// <param name="model">The semantic model of the file.</param>
    /// <param name="routine">The declaration.</param>
    /// <returns>The row, or <see langword="null"/> for a declaration without a body.</returns>
    public static JsonObject? Measure(MeasuredSource source, SemanticModel model, BaseMethodDeclarationSyntax routine)
    {
        var body = (SyntaxNode?)routine.Body ?? routine.ExpressionBody;
        if (body is null || model.GetDeclaredSymbol(routine) is not IMethodSymbol symbol)
        {
            return null;
        }

        var decisions = body.DescendantNodesAndSelf(static node => node is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax)
            .Count(IsDecision);
        var points = CognitiveComplexity.Measure(routine);
        var (file, line, endLine) = source.Place(routine);
        return new JsonObject
        {
            ["name"] = RoutineName.Of(symbol),
            ["file"] = file,
            ["line"] = line,
            ["sourceLines"] = endLine - line + 1,
            ["parameters"] = symbol.Parameters.Length,
            ["cognitiveComplexity"] = points.Sum(static point => point.Cost),
            ["contributions"] = new JsonArray(
                [.. points.Select(point => new JsonObject { ["line"] = source.Line(point.Location), ["cost"] = point.Cost })]),
            ["branchComplexity"] = 1 + decisions,
        };
    }

    private static bool IsDecision(SyntaxNode node) =>
        node.Kind() is SyntaxKind.IfStatement or SyntaxKind.ForStatement or SyntaxKind.ForEachStatement
            or SyntaxKind.ForEachVariableStatement or SyntaxKind.WhileStatement or SyntaxKind.DoStatement
            or SyntaxKind.CatchClause or SyntaxKind.CatchFilterClause or SyntaxKind.ConditionalExpression
            or SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression
            or SyntaxKind.CaseSwitchLabel or SyntaxKind.CasePatternSwitchLabel or SyntaxKind.WhenClause
            or SyntaxKind.AndPattern or SyntaxKind.OrPattern
        || node is SwitchExpressionArmSyntax { Pattern: not DiscardPatternSyntax };
}
