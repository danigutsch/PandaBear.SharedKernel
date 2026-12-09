using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Style.Analyzers;

/// <summary>Describes the declarations SKSTYLE021 inspects: methods, local functions, lambdas, and anonymous methods.</summary>
internal static class AsyncFunction
{
    /// <summary>Returns true for the declarations that can carry the <see langword="async"/> modifier.</summary>
    public static bool IsFunction(SyntaxNode node) =>
        node is MethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax;

    /// <summary>Returns the method symbol of a method, local function, lambda, or anonymous method.</summary>
    public static IMethodSymbol? GetSymbol(SyntaxNode function, SemanticModel model, CancellationToken ct) =>
        function is AnonymousFunctionExpressionSyntax
            ? model.GetSymbolInfo(function, ct).Symbol as IMethodSymbol
            : model.GetDeclaredSymbol(function, ct) as IMethodSymbol;

    /// <summary>Returns the block or expression body of a function, or null when it has none.</summary>
    public static SyntaxNode? GetBody(SyntaxNode function) => function switch
    {
        MethodDeclarationSyntax method => (SyntaxNode?)method.Body ?? method.ExpressionBody?.Expression,
        LocalFunctionStatementSyntax local => (SyntaxNode?)local.Body ?? local.ExpressionBody?.Expression,
        AnonymousFunctionExpressionSyntax anonymous => anonymous.Body,
        _ => null,
    };

    /// <summary>Returns the expressions the function returns, without entering nested functions.</summary>
    public static IEnumerable<ExpressionSyntax> ReturnedExpressions(SyntaxNode function) => GetBody(function) switch
    {
        ExpressionSyntax expression => [expression],
        BlockSyntax block => block.DescendantNodes(static node => !IsFunction(node))
            .OfType<ReturnStatementSyntax>()
            .Select(static statement => statement.Expression)
            .OfType<ExpressionSyntax>(),
        _ => [],
    };

    /// <summary>Returns true when the function has no parameter, receiver, attribute, or context that forbids <see langword="async"/>.</summary>
    public static bool CanBeAsync(IMethodSymbol symbol, SyntaxNode function) =>
        symbol.Parameters.All(static parameter => parameter.RefKind == RefKind.None
            && parameter.Type is { IsRefLikeType: false, TypeKind: not (TypeKind.Pointer or TypeKind.FunctionPointer) })
        && (symbol.IsStatic || symbol.ContainingType is not { IsRefLikeType: true })
        && (symbol.MethodImplementationFlags & MethodImplAttributes.Synchronized) == 0
        && !function.AncestorsAndSelf().Any(IsUnsafe);

    private static bool IsUnsafe(SyntaxNode node) => node switch
    {
        UnsafeStatementSyntax => true,
        MemberDeclarationSyntax member => member.Modifiers.Any(SyntaxKind.UnsafeKeyword),
        LocalFunctionStatementSyntax local => local.Modifiers.Any(SyntaxKind.UnsafeKeyword),
        _ => false,
    };

    /// <summary>Returns true when the node sits in a <see langword="lock"/>, <see langword="fixed"/>, or <see langword="unsafe"/> statement of the function, where an await cannot be written.</summary>
    public static bool IsInsideAwaitFreeStatement(SyntaxNode expression, SyntaxNode function) =>
        expression.Ancestors()
            .TakeWhile(ancestor => ancestor != function)
            .Any(static ancestor => ancestor is LockStatementSyntax or FixedStatementSyntax or UnsafeStatementSyntax);

    /// <summary>
    /// A lambda counts only when its target declares a task-returning delegate. A lambda bound to a generic delegate whose
    /// return type is a type parameter (a projection such as <c>Select(x =&gt; Load(x))</c>) produces a task as a value, and an
    /// expression tree cannot hold an async lambda.
    /// </summary>
    public static bool IsTaskDelegate(AnonymousFunctionExpressionSyntax anonymous, SemanticModel model, CancellationToken ct)
    {
        if (anonymous.AncestorsAndSelf().OfType<AnonymousFunctionExpressionSyntax>().Any(lambda => IsExpressionTree(lambda, model, ct)))
        {
            return false;
        }

        return anonymous.Parent is not ArgumentSyntax argument
            || model.GetOperation(argument, ct) is not IArgumentOperation { Parameter.OriginalDefinition.Type: var parameterType }
            || parameterType is not INamedTypeSymbol { DelegateInvokeMethod.ReturnType.TypeKind: TypeKind.TypeParameter };
    }

    private static bool IsExpressionTree(AnonymousFunctionExpressionSyntax lambda, SemanticModel model, CancellationToken ct) =>
        model.GetTypeInfo(lambda, ct).ConvertedType is { Name: "Expression", ContainingNamespace: { Name: "Expressions", ContainingNamespace.Name: "Linq" } };
}
