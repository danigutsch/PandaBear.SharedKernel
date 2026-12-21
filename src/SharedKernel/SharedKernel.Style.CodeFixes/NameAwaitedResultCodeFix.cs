using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Moves an <c>await</c> into a named variable declared before its statement, for <c>SKSTYLE035</c>.</summary>
internal static class NameAwaitedResultCodeFix
{
    /// <summary>Offers the fix where awaiting before the statement keeps the order of evaluation.</summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The SKSTYLE035 diagnostic.</param>
    internal static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var document = context.Document;
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not AwaitExpressionSyntax awaited
            || AwaitHoisting.StatementEvaluatingFirst(awaited) is not { } statement)
        {
            return;
        }

        var line = text.Lines.GetLineFromPosition(statement.SpanStart);
        var indentation = text.ToString(TextSpan.FromBounds(line.Start, statement.SpanStart));
        if (!string.IsNullOrWhiteSpace(indentation))
        {
            return;
        }

        var name = AwaitedResultName.For(awaited.Expression, statement);
        var lineBreak = text.ToString(TextSpan.FromBounds(line.End, line.EndIncludingLineBreak));
        var replaced = awaited.Parent is ParenthesizedExpressionSyntax parentheses ? (SyntaxNode)parentheses : awaited;
        var updated = document.WithText(text.WithChanges(
            new TextChange(new TextSpan(line.Start, 0), $"{indentation}var {name} = {awaited};{(lineBreak.Length > 0 ? lineBreak : "\n")}"),
            new TextChange(replaced.Span, name)));
        context.RegisterCodeFix(
            CodeAction.Create(
                "Name the awaited result",
                _ => Task.FromResult(updated),
                equivalenceKey: StyleDiagnosticIds.AwaitMemberAccess),
            diagnostic);
    }
}
