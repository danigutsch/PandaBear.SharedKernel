using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Replaces the literal rule or category of a suppression with its constant and imports the constants, for <c>SKSTYLE033</c>.</summary>
/// <remarks>Fix All rewrites each document once, because the batch fixer drops fixes that add the same import.</remarks>
internal sealed class UseSuppressionConstantCodeFix : DocumentBasedFixAllProvider
{
    /// <summary>Offers the replacement when the project has a constant with the value of the literal.</summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The SKSTYLE033 diagnostic.</param>
    internal static Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        if (Constant(diagnostic) is { } constant)
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Use " + constant,
                    async ct => await Apply(context.Document, [diagnostic], ct).ConfigureAwait(false),
                    equivalenceKey: StyleDiagnosticIds.SuppressionLiteral),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task<Document?> FixAllAsync(FixAllContext fixAllContext, Document document, ImmutableArray<Diagnostic> diagnostics) =>
        await Apply(document, diagnostics, fixAllContext.CancellationToken).ConfigureAwait(false);

    private static async Task<Document> Apply(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken ct)
    {
        if (await document.GetSyntaxRootAsync(ct).ConfigureAwait(false) is not CompilationUnitSyntax root
            || await document.GetSemanticModelAsync(ct).ConfigureAwait(false) is not { } model)
        {
            return document;
        }

        var text = await document.GetTextAsync(ct).ConfigureAwait(false);
        var changes = new List<TextChange>();
        var import = false;
        foreach (var diagnostic in diagnostics)
        {
            if (Constant(diagnostic) is not { } constant)
            {
                continue;
            }

            var span = diagnostic.Location.SourceSpan;
            var typeName = constant.Split('.')[0];
            var inScope = model.LookupNamespacesAndTypes(span.Start, name: typeName);
            import |= inScope.IsEmpty;
            changes.Add(new TextChange(
                span,
                inScope.All(symbol => symbol.ToDisplayString() == SuppressionConstants.Qualify(typeName)) ? constant : SuppressionConstants.Qualify(constant)));
        }

        if (import)
        {
            changes.Add(NamespaceImport.Add(root, text, SuppressionConstants.Namespace));
        }

        return document.WithText(text.WithChanges(changes));
    }

    private static string? Constant(Diagnostic diagnostic) =>
        diagnostic.Properties.TryGetValue(SuppressionConstants.DiagnosticProperty, out var constant) ? constant : null;
}
