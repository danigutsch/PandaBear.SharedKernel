using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Makes a function that returns another call's task async and awaits the task, for <c>SKSTYLE021</c>.</summary>
internal static class AwaitReturnedTaskCodeFix
{
    /// <summary>Offers the rewrite when the function at the diagnostic still elides an await and every return can be rewritten.</summary>
    internal static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var document = context.Document;
        var span = diagnostic.Location.SourceSpan;
        if (await Rewrite(document, span, context.CancellationToken).ConfigureAwait(false) is null)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                "Add async and await the returned task",
                async ct => await Rewrite(document, span, ct).ConfigureAwait(false) ?? document,
                equivalenceKey: StyleDiagnosticIds.ElidedAwait),
            diagnostic);
    }

    private static async Task<Document?> Rewrite(Document document, TextSpan span, CancellationToken ct)
    {
        var root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(ct).ConfigureAwait(false);
        if (root is null || model is null || !root.FullSpan.Contains(span))
        {
            return null;
        }

        var types = new TaskTypes(model.Compilation);
        var function = root.FindNode(span, getInnermostNodeForTie: true).AncestorsAndSelf().FirstOrDefault(AsyncFunction.IsFunction);
        if (function is null
            || !ElidedAwait.Elides(function, model, types, ct)
            || AsyncFunction.GetSymbol(function, model, ct) is not { } symbol
            || AsyncFunction.GetBody(function) is not { } body)
        {
            return null;
        }

        var awaited = new AwaitedExpression(model, types, symbol.ReturnType, ConfigureAwaitPolicy.IsRequired(model.Compilation, root.SyntaxTree, ct), ct);
        var rewritten = body switch
        {
            BlockSyntax block => new ReturnedTaskAwaiter(awaited, block).Visit(block),
            ExpressionSyntax expression when awaited.HasResult => awaited.Value(expression),
            ExpressionSyntax expression => awaited.Await(expression),
            _ => body,
        };
        return awaited.Failed
            ? null
            : document.WithSyntaxRoot(root.ReplaceNode(function, AsyncModifier.Add(function.ReplaceNode(body, rewritten))));
    }
}
