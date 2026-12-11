using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace SharedKernel.Style.CodeFixes;

internal static class UseTimeProviderCodeFix
{
    public static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null
            || root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not ExpressionSyntax expression
            || model.GetSymbolInfo(expression, context.CancellationToken).Symbol is not IPropertySymbol property)
        {
            return;
        }

        var suffix = (property.ContainingType.ToDisplayString(), property.Name) switch
        {
            ("System.DateTimeOffset", "UtcNow") => ".GetUtcNow()",
            ("System.DateTimeOffset", "Now") => ".GetLocalNow()",
            ("System.DateTime", "UtcNow") => ".GetUtcNow().UtcDateTime",
            _ => null,
        };
        if (suffix is null)
        {
            return;
        }

        if (TimeProviderInScope.Find(model, expression.SpanStart) is not { } receiver)
        {
            return;
        }

        var replacement = SyntaxFactory.ParseExpression(receiver.ToString() + suffix).WithTriviaFrom(expression).WithAdditionalAnnotations(Formatter.Annotation);
        var updated = context.Document.WithSyntaxRoot(root.ReplaceNode(expression, replacement));
        var compilation = await updated.Project.GetCompilationAsync(context.CancellationToken).ConfigureAwait(false);
        if (compilation is null || compilation.GetDiagnostics(context.CancellationToken).Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            return;
        }

        context.RegisterCodeFix(CodeAction.Create("Use the in-scope TimeProvider", _ => Task.FromResult(updated), "UseTimeProvider"), diagnostic);
    }
}
