using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>
/// Declares a <c>dynamic</c> local with the static type of its initializer, for <c>SKSTYLE027</c>, when the local is only assigned
/// values of that type and passed as an argument, and every call it is passed to binds to an overload the runtime binder could choose.
/// </summary>
internal static class StaticTypeForDynamicCodeFix
{
    private static readonly SyntaxAnnotation CallAnnotation = new(nameof(StaticTypeForDynamicCodeFix));

    /// <summary>Offers the replacement when the rewritten document compiles and keeps every call on one of its late-bound candidates.</summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The SKSTYLE027 diagnostic.</param>
    internal static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var document = context.Document;
        var ct = context.CancellationToken;
        var root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(ct).ConfigureAwait(false);
        if (root is null
            || model is null
            || root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not IdentifierNameSyntax dynamicName
            || dynamicName.Parent is not VariableDeclarationSyntax { Variables.Count: 1, Parent: LocalDeclarationStatementSyntax { Parent: BlockSyntax scope } } declaration
            || declaration.Variables[0] is not { Initializer.Value: { } initializer } variable
            || model.GetDeclaredSymbol(variable, ct) is not ILocalSymbol local
            || model.GetTypeInfo(initializer, ct).Type is not { TypeKind: not (TypeKind.Dynamic or TypeKind.Error) } staticType
            || staticType.IsAnonymousType
            || Uses(scope, local, staticType, model, ct) is not { } calls
            || (calls.Exists(static call => call.Candidates.Length > 1) && !IsExactRuntimeType(staticType, initializer, scope, local, model, ct)))
        {
            return;
        }

        var typeName = SyntaxFactory.ParseTypeName(staticType.ToMinimalDisplayString(model, dynamicName.SpanStart)).WithTriviaFrom(dynamicName);
        var annotated = root.ReplaceNodes(
            calls.Select(static call => call.Node).Append(dynamicName),
            (original, current) => original == dynamicName ? typeName : current.WithAdditionalAnnotations(CallAnnotation));
        var updated = document.WithSyntaxRoot(annotated);
        if (!await BindsToCandidates(updated, calls, ct).ConfigureAwait(false))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                $"Declare the local as '{staticType.ToMinimalDisplayString(model, dynamicName.SpanStart)}'",
                _ => Task.FromResult(updated),
                equivalenceKey: StyleDiagnosticIds.DynamicType),
            diagnostic);
    }

    // Returns the calls the local is passed to, in document order, or null when the local is used in any other way.
    private static List<(SyntaxNode Node, string[] Candidates)>? Uses(BlockSyntax scope, ILocalSymbol local, ITypeSymbol staticType, SemanticModel model, CancellationToken ct)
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

    // With several overloads, the runtime binder chooses by the value's run-time type, which equals the static type only for a
    // non-nullable value type or a sealed type whose values are never null.
    private static bool IsExactRuntimeType(ITypeSymbol type, ExpressionSyntax initializer, BlockSyntax scope, ILocalSymbol local, SemanticModel model, CancellationToken ct)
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

    private static async Task<bool> BindsToCandidates(Document updated, List<(SyntaxNode Node, string[] Candidates)> calls, CancellationToken ct)
    {
        var root = await updated.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        var model = await updated.GetSemanticModelAsync(ct).ConfigureAwait(false);
        if (root is null || model is null || model.GetDiagnostics(cancellationToken: ct).Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            return false;
        }

        var rewritten = root.GetAnnotatedNodes(CallAnnotation).ToArray();
        return rewritten.Length == calls.Count
            && rewritten.Zip(calls, (node, call) => (node, call.Candidates))
                .All(pair => model.GetSymbolInfo(pair.node, ct).Symbol is IMethodSymbol bound
                    && pair.Candidates.Contains(CandidateId(bound), StringComparer.Ordinal));
    }

    // The rewritten document binds in a new compilation, whose source symbols never equal the original ones, so the overloads are
    // compared by their documentation comment IDs.
    private static string CandidateId(IMethodSymbol method) =>
        method.OriginalDefinition.GetDocumentationCommentId() ?? method.OriginalDefinition.ToDisplayString();
}
