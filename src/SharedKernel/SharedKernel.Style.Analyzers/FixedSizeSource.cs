using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Recognizes a reader over content whose size is fixed before the read, which needs no limit.</summary>
internal static class FixedSizeSource
{
    /// <summary>
    /// Returns whether the reader is created in the same member over content whose size is already fixed: a stream in memory, or a
    /// resource that the build embeds in an assembly.
    /// </summary>
    public static bool IsReadBy(InvocationExpressionSyntax invocation, SyntaxNodeAnalysisContext context) =>
        invocation.Expression is MemberAccessExpressionSyntax { Expression: var receiver }
        && Value(receiver, context) is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: { Count: > 0 } arguments } creation
        && IsNamed(context.SemanticModel.GetTypeInfo(creation, context.CancellationToken).Type, "StreamReader", "IO")
        && (IsNamed(context.SemanticModel.GetTypeInfo(arguments[0].Expression, context.CancellationToken).Type, "MemoryStream", "IO")
            || (Value(arguments[0].Expression, context) is InvocationExpressionSyntax opened
                && context.SemanticModel.GetSymbolInfo(opened, context.CancellationToken).Symbol is IMethodSymbol { Name: "GetManifestResourceStream" } method
                && IsNamed(method.ContainingType, "Assembly", "Reflection")));

    /// <summary>Returns the expression that gives a value: the initializer of a <c>using</c> local, which cannot change, without a null check.</summary>
    private static ExpressionSyntax Value(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        if (expression is IdentifierNameSyntax
            && context.SemanticModel.GetSymbolInfo(expression, context.CancellationToken).Symbol is ILocalSymbol { IsUsing: true } local
            && local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.CancellationToken) is VariableDeclaratorSyntax { Initializer.Value: var initializer })
        {
            expression = initializer;
        }

        return expression switch
        {
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression, Right: ThrowExpressionSyntax } coalesce => coalesce.Left,
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppressed => suppressed.Operand,
            _ => expression
        };
    }

    private static bool IsNamed(ITypeSymbol? type, string name, string systemNamespace) =>
        type is { ContainingNamespace: { ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } parent }
        && type.Name == name
        && parent.Name == systemNamespace;
}
