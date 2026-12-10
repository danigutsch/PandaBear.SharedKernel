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

    /// <summary>
    /// Returns true when the node sits in a <see langword="lock"/>, <see langword="fixed"/>, or <see langword="unsafe"/> statement of the
    /// function, where an await cannot be written, or in the scope of <c>ExecutionContext.SuppressFlow()</c>, which must be undone on
    /// the thread that called it and so cannot hold an await.
    /// </summary>
    public static bool IsInsideAwaitFreeStatement(SyntaxNode expression, SyntaxNode function, SemanticModel model, CancellationToken ct) =>
        expression.Ancestors()
            .TakeWhile(ancestor => ancestor != function)
            .Any(ancestor => ancestor is LockStatementSyntax or FixedStatementSyntax or UnsafeStatementSyntax
                || (ancestor is UsingStatementSyntax statement && SuppressesFlow(statement, model, ct)))
        || FollowsFlowSuppressionDeclaration(expression, function, model, ct);

    private static bool SuppressesFlow(UsingStatementSyntax statement, SemanticModel model, CancellationToken ct) =>
        IsAsyncFlowControl(statement.Expression is { } resource
            ? model.GetTypeInfo(resource, ct).Type
            : statement.Declaration is { } declaration ? model.GetTypeInfo(declaration.Type, ct).Type : null);

    // A using declaration such as `using var flow = ExecutionContext.SuppressFlow();` holds its scope to the end of the enclosing block.
    private static bool FollowsFlowSuppressionDeclaration(SyntaxNode expression, SyntaxNode function, SemanticModel model, CancellationToken ct)
    {
        foreach (var statement in expression.Ancestors().TakeWhile(ancestor => ancestor != function).OfType<StatementSyntax>())
        {
            if (statement.Parent is not BlockSyntax block)
            {
                continue;
            }

            foreach (var earlier in block.Statements.TakeWhile(candidate => candidate != statement))
            {
                if (earlier is LocalDeclarationStatementSyntax { UsingKeyword.RawKind: (int)SyntaxKind.UsingKeyword } declaration
                    && IsAsyncFlowControl(model.GetTypeInfo(declaration.Declaration.Type, ct).Type))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsAsyncFlowControl(ITypeSymbol? type) =>
        type is { Name: "AsyncFlowControl", ContainingNamespace: { Name: "Threading", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } };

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
