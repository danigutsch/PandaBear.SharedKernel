using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Moves an <c>await</c> into a named variable declared before its statement, for <c>SKSTYLE035</c>.</summary>
internal static class NameAwaitedResultCodeFix
{
    private static readonly string[] Verbs = ["Get", "Read", "Load", "Find", "Create", "Fetch", "Query", "Try"];

    /// <summary>Offers the fix where awaiting before the statement keeps the order of evaluation.</summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The SKSTYLE035 diagnostic.</param>
    internal static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var document = context.Document;
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not AwaitExpressionSyntax awaited
            || StatementEvaluatingFirst(awaited) is not { } statement)
        {
            return;
        }

        var line = text.Lines.GetLineFromPosition(statement.SpanStart);
        var indentation = text.ToString(TextSpan.FromBounds(line.Start, statement.SpanStart));
        if (!string.IsNullOrWhiteSpace(indentation))
        {
            return;
        }

        var name = Unused(Name(awaited.Expression), statement);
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

    // The await can move in front of its statement only if nothing that does work, or decides whether it runs, comes before it.
    private static StatementSyntax? StatementEvaluatingFirst(AwaitExpressionSyntax awaited)
    {
        SyntaxNode current = awaited;
        foreach (var parent in awaited.Ancestors())
        {
            if (parent is StatementSyntax statement)
            {
                return statement is LocalDeclarationStatementSyntax or ExpressionStatementSyntax or ReturnStatementSyntax
                    or ThrowStatementSyntax or CommonForEachStatementSyntax or IfStatementSyntax or SwitchStatementSyntax or YieldStatementSyntax
                    && statement.Parent is BlockSyntax or SwitchSectionSyntax
                    ? statement
                    : null;
            }

            if (!RunsFirst(current, parent))
            {
                return null;
            }

            current = parent;
        }

        return null;
    }

    private static bool RunsFirst(SyntaxNode child, SyntaxNode parent) => parent switch
    {
        AnonymousFunctionExpressionSyntax or ArrowExpressionClauseSyntax => false,
        BinaryExpressionSyntax binary => child == binary.Left || (IsInert(binary.Left) && !IsShortCircuit(binary)),
        ConditionalExpressionSyntax conditional => child == conditional.Condition,
        ConditionalAccessExpressionSyntax access => child == access.Expression,
        AssignmentExpressionSyntax assignment => child == assignment.Right && assignment.Left is IdentifierNameSyntax or DeclarationExpressionSyntax
            && !assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression),
        ArgumentSyntax or BracketedArgumentListSyntax => true,
        ArgumentListSyntax list => list.Arguments.TakeWhile(argument => argument != child).All(static argument => IsInert(argument.Expression)),
        InvocationExpressionSyntax invocation => child == invocation.Expression || IsInert(invocation.Expression),
        ElementAccessExpressionSyntax element => child == element.Expression || IsInert(element.Expression),
        VariableDeclaratorSyntax or EqualsValueClauseSyntax => true,
        VariableDeclarationSyntax declaration => child == declaration.Variables[0],
        ExpressionSyntax or InterpolationSyntax => true,
        _ => false,
    };

    private static bool IsShortCircuit(BinaryExpressionSyntax binary) =>
        binary.IsKind(SyntaxKind.LogicalAndExpression)
        || binary.IsKind(SyntaxKind.LogicalOrExpression)
        || binary.IsKind(SyntaxKind.CoalesceExpression);

    private static bool IsInert(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax or IdentifierNameSyntax or ThisExpressionSyntax or PredefinedTypeSyntax or TypeOfExpressionSyntax => true,
        MemberAccessExpressionSyntax member => IsInert(member.Expression),
        _ => false,
    };

    private static string Name(ExpressionSyntax expression)
    {
        while (expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } configured })
        {
            expression = configured.Expression;
        }

        var called = expression is InvocationExpressionSyntax invocation ? Simple(invocation.Expression) : string.Empty;
        var verb = Verbs.FirstOrDefault(candidate => called.StartsWith(candidate, StringComparison.Ordinal)
            && (called.Length == candidate.Length || char.IsUpper(called[candidate.Length])));
        var noun = verb is null ? string.Empty : called.Substring(verb.Length);
        if (noun.EndsWith("Async", StringComparison.Ordinal))
        {
            noun = noun.Substring(0, noun.Length - "Async".Length);
        }

        var name = noun.Length == 0 ? "result" : char.ToLowerInvariant(noun[0]) + noun.Substring(1);
        return SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "result";
    }

    private static string Simple(ExpressionSyntax expression) => expression switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        _ => string.Empty,
    };

    private static string Unused(string name, StatementSyntax statement)
    {
        var scope = statement.FirstAncestorOrSelf<MemberDeclarationSyntax>() ?? (SyntaxNode)statement.SyntaxTree.GetRoot();
        var taken = new HashSet<string>(
            scope.DescendantTokens().Where(static token => token.IsKind(SyntaxKind.IdentifierToken)).Select(static token => token.ValueText),
            StringComparer.Ordinal);
        var candidate = name;
        for (var suffix = 1; taken.Contains(candidate); suffix++)
        {
            candidate = name + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return candidate;
    }
}
