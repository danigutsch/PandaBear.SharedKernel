using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Finds how a <c>dynamic</c> local is used and which overloads its calls can bind to, for the SKSTYLE027 code fix.</summary>
internal static class DynamicLocalCalls
{
    /// <summary>Returns the calls the local is passed to, in document order, or <see langword="null"/> when the local is used in any other way.</summary>
    /// <param name="scope">The block that declares the local.</param>
    /// <param name="local">The <c>dynamic</c> local.</param>
    /// <param name="staticType">The static type of the local's initializer.</param>
    /// <param name="model">The semantic model of the document.</param>
    /// <param name="ct">A token that cancels the search.</param>
    internal static List<(SyntaxNode Node, string[] Candidates)>? Find(BlockSyntax scope, ILocalSymbol local, ITypeSymbol staticType, SemanticModel model, CancellationToken ct)
    {
        var calls = new List<(SyntaxNode Node, string[] Candidates)>();
        foreach (var reference in scope.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (reference.Identifier.ValueText != local.Name
                || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(reference, ct).Symbol, local))
            {
                continue;
            }

            if (reference.Parent is AssignmentExpressionSyntax { Parent: ExpressionStatementSyntax } assignment
                && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                && assignment.Left == reference
                && SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(assignment.Right, ct).Type, staticType))
            {
                continue;
            }

            if (reference.Parent is not ArgumentSyntax { RefKindKeyword.RawKind: 0, Parent: ArgumentListSyntax { Parent: { } call } }
                || !IsResultKept(call)
                || Candidates(model.GetSymbolInfo(call, ct)) is not { Length: > 0 } candidates)
            {
                return null;
            }

            if (!calls.Exists(existing => existing.Node == call))
            {
                calls.Add((call, [.. candidates.OfType<IMethodSymbol>().Select(static method => CandidateId(method))]));
            }
        }

        calls.Sort(static (left, right) => left.Node.SpanStart.CompareTo(right.Node.SpanStart));
        return calls;
    }

    // With one applicable overload the compiler names it as the symbol; with several, the runtime binder chooses among the candidates.
    private static ImmutableArray<ISymbol> Candidates(SymbolInfo info) =>
        info.Symbol is IMethodSymbol method
            ? [method]
            : info.CandidateReason == CandidateReason.LateBound ? info.CandidateSymbols : [];

    // A dynamic call is itself dynamic; a static call keeps the meaning of the surrounding code only when its result is discarded
    // or converted to an explicitly declared type. A constructor call has the static type of the object it creates either way.
    private static bool IsResultKept(SyntaxNode call) => call switch
    {
        BaseObjectCreationExpressionSyntax => true,
        InvocationExpressionSyntax { Parent: ExpressionStatementSyntax } => true,
        InvocationExpressionSyntax { Parent: AwaitExpressionSyntax { Parent: ExpressionStatementSyntax } } => true,
        InvocationExpressionSyntax { Parent: EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } } } =>
            !declaration.Type.IsVar && declaration.Type is not IdentifierNameSyntax { Identifier.ValueText: "dynamic" },
        _ => false,
    };

    /// <summary>Returns whether every value assigned to the local has the static type as its run-time type.</summary>
    /// <param name="type">The static type.</param>
    /// <param name="initializer">The local's initializer.</param>
    /// <param name="scope">The block that declares the local.</param>
    /// <param name="local">The local.</param>
    /// <param name="model">The semantic model of the document.</param>
    /// <param name="ct">A token that cancels the search.</param>
    /// <remarks>With several overloads, the runtime binder chooses by the value's run-time type, which equals the static type
    /// only for a non-nullable value type or a sealed type whose values are never null.</remarks>
    internal static bool HasExactRuntimeType(ITypeSymbol type, ExpressionSyntax initializer, BlockSyntax scope, ILocalSymbol local, SemanticModel model, CancellationToken ct)
    {
        if (type.IsValueType)
        {
            return type.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T;
        }

        if (!type.IsSealed)
        {
            return false;
        }

        var values = scope.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Where(assignment => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left, ct).Symbol, local))
            .Select(static assignment => assignment.Right)
            .Prepend(initializer);
        return values.All(static value => value is BaseObjectCreationExpressionSyntax or InterpolatedStringExpressionSyntax or ArrayCreationExpressionSyntax
            or LiteralExpressionSyntax { RawKind: not (int)SyntaxKind.NullLiteralExpression and not (int)SyntaxKind.DefaultLiteralExpression });
    }

    /// <summary>Returns the identity of an overload that stays stable across compilations.</summary>
    /// <param name="method">The overload.</param>
    /// <remarks>The rewritten document binds in a new compilation, whose source symbols never equal the original ones, so the
    /// overloads are compared by their documentation comment IDs.</remarks>
    internal static string CandidateId(IMethodSymbol method) =>
        method.OriginalDefinition.GetDocumentationCommentId() ?? method.OriginalDefinition.ToDisplayString();
}
