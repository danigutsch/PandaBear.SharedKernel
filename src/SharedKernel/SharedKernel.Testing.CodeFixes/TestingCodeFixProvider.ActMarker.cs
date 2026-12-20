using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SharedKernel.Testing.CodeFixes;

public sealed partial class TestingCodeFixProvider
{
    // Offers markers only where the phases cannot be read two ways: one statement, or one result followed only by assertions on it.
    private static async Task RegisterActMarkerFix(CodeFixContext context, Document document, Diagnostic diagnostic, SyntaxNode syntaxRoot)
    {
        var method = syntaxRoot.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (method?.Body is not { Statements.Count: > 0 } body
            || body.DescendantTrivia().Any(static trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)))
        {
            return;
        }

        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        var statements = body.Statements;
        var lineBreak = text.ToString().Contains("\r\n") ? "\r\n" : "\n";
        var changes = new List<TextChange>();
        if (statements.Count == 1)
        {
            changes.Add(Marker(text, statements[0], "// Act, Assert", lineBreak, separated: false));
        }
        else if (IsResultThenAssertions(statements))
        {
            changes.Add(Marker(text, statements[0], "// Act", lineBreak, separated: false));
            changes.Add(Marker(text, statements[1], "// Assert", lineBreak, separated: true));
        }
        else
        {
            return;
        }

        var updated = document.WithText(text.WithChanges(changes));
        context.RegisterCodeFix(
            CodeAction.Create("Mark the test phases", _ => Task.FromResult(updated), equivalenceKey: "MarkTestPhases"),
            diagnostic);
    }

    private static TextChange Marker(SourceText text, StatementSyntax statement, string marker, string lineBreak, bool separated)
    {
        var line = text.Lines.GetLineFromPosition(statement.SpanStart);
        var indentation = text.ToString(TextSpan.FromBounds(line.Start, statement.SpanStart));
        var previousIsBlank = line.LineNumber > 0 && text.Lines[line.LineNumber - 1].ToString().Trim().Length == 0;
        var separator = separated && !previousIsBlank ? lineBreak : string.Empty;
        return new TextChange(new TextSpan(line.Start, 0), separator + indentation + marker + lineBreak);
    }

    private static bool IsResultThenAssertions(SyntaxList<StatementSyntax> statements) =>
        statements[0] is LocalDeclarationStatementSyntax { Declaration.Variables: { Count: 1 } variables }
        && variables[0].Initializer is not null
        && statements.Skip(1).All(statement => IsAssertionOn(statement, variables[0].Identifier.ValueText));

    private static bool IsAssertionOn(StatementSyntax statement, string local) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } }
        && access.Name.Identifier.ValueText.StartsWith("Should", StringComparison.Ordinal)
        && access.Expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => name.Identifier.ValueText == local);
}
