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
            || DynamicLocalCalls.Find(scope, local, staticType, model, ct) is not { } calls
            || (calls.Exists(static call => call.Candidates.Length > 1) && !DynamicLocalCalls.HasExactRuntimeType(staticType, initializer, scope, local, model, ct)))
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
                    && pair.Candidates.Contains(DynamicLocalCalls.CandidateId(bound), StringComparer.Ordinal));
    }
}
