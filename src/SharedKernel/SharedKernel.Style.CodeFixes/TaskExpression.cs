using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Reads the shape of a returned task expression for the SKSTYLE021 fix.</summary>
internal static class TaskExpression
{
    /// <summary>Returns the operands a conditional, switch, or coalescing expression can evaluate to, or the expression itself.</summary>
    public static IEnumerable<ExpressionSyntax> Leaves(ExpressionSyntax expression) => PendingTask.Unwrap(expression) switch
    {
        ConditionalExpressionSyntax conditional => Leaves(conditional.WhenTrue).Concat(Leaves(conditional.WhenFalse)),
        SwitchExpressionSyntax @switch => @switch.Arms.SelectMany(static arm => Leaves(arm.Expression)),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } coalesce => Leaves(coalesce.Left).Concat(Leaves(coalesce.Right)),
        var core => [core],
    };

    /// <summary>Returns true for <c>default</c> and <c>default(T)</c>.</summary>
    public static bool IsDefault(ExpressionSyntax core) =>
        core.IsKind(SyntaxKind.DefaultLiteralExpression) || core is DefaultExpressionSyntax;
}
