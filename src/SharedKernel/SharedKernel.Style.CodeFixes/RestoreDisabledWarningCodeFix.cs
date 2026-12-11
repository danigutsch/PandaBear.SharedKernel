using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Adds the <c>#pragma warning restore</c> that ends an unrestored disable after the statement or member it precedes, for <c>SKSTYLE026</c>.</summary>
internal static class RestoreDisabledWarningCodeFix
{
    /// <summary>Offers the restore when a statement or member declaration starts right after the directive.</summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The SKSTYLE026 diagnostic.</param>
    internal static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var document = context.Document;
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null
            || PragmaWarningEdit.Find(root, diagnostic.Location.SourceSpan) is not ({ } directive, { } codes)
            || PragmaWarningEdit.Target(directive) is not { } target)
        {
            return;
        }

        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        var restore = "#pragma warning restore" + (codes.Contains(PragmaWarningScope.AllWarnings) ? string.Empty : " " + string.Join(", ", codes));
        var indentation = PragmaWarningEdit.Indentation(text, directive.SpanStart);
        var lineBreak = PragmaWarningEdit.LineBreak(directive);
        var last = target.GetLastToken();
        var endOfLine = last.TrailingTrivia.FirstOrDefault(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia));
        var change = endOfLine.IsKind(SyntaxKind.EndOfLineTrivia)
            ? new TextChange(new TextSpan(endOfLine.FullSpan.End, 0), indentation + restore + lineBreak)
            : new TextChange(new TextSpan(last.Span.End, 0), lineBreak + indentation + restore + (last.GetNextToken().IsKind(SyntaxKind.None) ? string.Empty : lineBreak));
        var updated = document.WithText(text.WithChanges(change));
        context.RegisterCodeFix(
            CodeAction.Create(
                $"Add '{restore}' after the {(target is Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax ? "statement" : "declaration")}",
                _ => Task.FromResult(updated),
                equivalenceKey: StyleDiagnosticIds.UnrestoredPragma + ".Restore"),
            diagnostic);
    }
}
