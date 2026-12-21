using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Names the variable that holds an awaited result after the method that is awaited.</summary>
internal static class AwaitedResultName
{
    private static readonly string[] Verbs = ["Get", "Read", "Load", "Find", "Create", "Fetch", "Query", "Try"];

    /// <summary>Returns a name that no identifier of the surrounding member already uses.</summary>
    /// <param name="awaited">The awaited expression.</param>
    /// <param name="statement">The statement the variable is declared before.</param>
    internal static string For(ExpressionSyntax awaited, StatementSyntax statement)
    {
        var name = Noun(awaited);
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

    private static string Noun(ExpressionSyntax expression)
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
}
