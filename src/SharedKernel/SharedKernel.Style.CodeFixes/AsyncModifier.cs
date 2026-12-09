using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Adds the <see langword="async"/> modifier to a method, local function, lambda, or anonymous method.</summary>
internal static class AsyncModifier
{
    /// <summary>Returns the function with <see langword="async"/> as its last modifier, before <see langword="partial"/> when present.</summary>
    public static SyntaxNode Add(SyntaxNode function) => function switch
    {
        MethodDeclarationSyntax { Modifiers.Count: 0 } method =>
            method.WithReturnType(method.ReturnType.WithLeadingTrivia()).WithModifiers(Leading(method.ReturnType.GetLeadingTrivia())),
        MethodDeclarationSyntax method => method.WithModifiers(Insert(method.Modifiers)),
        LocalFunctionStatementSyntax { Modifiers.Count: 0 } local =>
            local.WithReturnType(local.ReturnType.WithLeadingTrivia()).WithModifiers(Leading(local.ReturnType.GetLeadingTrivia())),
        LocalFunctionStatementSyntax local => local.WithModifiers(Insert(local.Modifiers)),
        AnonymousFunctionExpressionSyntax { Modifiers.Count: > 0 } anonymous => anonymous.WithModifiers(Insert(anonymous.Modifiers)),
        AnonymousFunctionExpressionSyntax anonymous => AddFirst(anonymous),
        _ => function,
    };

    private static AnonymousFunctionExpressionSyntax AddFirst(AnonymousFunctionExpressionSyntax anonymous)
    {
        var first = anonymous.GetFirstToken();
        return anonymous.ReplaceToken(first, first.WithLeadingTrivia()).WithModifiers(Leading(first.LeadingTrivia));
    }

    private static SyntaxTokenList Leading(SyntaxTriviaList leadingTrivia) =>
        SyntaxFactory.TokenList(SyntaxFactory.Token(leadingTrivia, SyntaxKind.AsyncKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space)));

    private static SyntaxTokenList Insert(SyntaxTokenList modifiers)
    {
        var partial = modifiers.IndexOf(SyntaxKind.PartialKeyword);
        return modifiers.Insert(
            partial < 0 ? modifiers.Count : partial,
            SyntaxFactory.Token(SyntaxKind.AsyncKeyword).WithTrailingTrivia(SyntaxFactory.Space));
    }
}
