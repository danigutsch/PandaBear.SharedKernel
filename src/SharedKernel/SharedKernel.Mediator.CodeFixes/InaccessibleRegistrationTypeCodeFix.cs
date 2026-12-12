using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace SharedKernel.Mediator.CodeFixes;

/// <summary>
/// Repairs inaccessible registration types by making them public; granting <c>InternalsVisibleTo</c> to the host is not offered, because a grant names only test assemblies.
/// </summary>
internal static class InaccessibleRegistrationTypeCodeFix
{
    /// <summary>
    /// Registers safe fixes for inaccessible registration diagnostics.
    /// </summary>
    /// <param name="context">The code-fix registration context.</param>
    /// <param name="diagnostic">The inaccessible registration diagnostic.</param>
    public static async Task RegisterAsync(CodeFixContext context, Diagnostic diagnostic)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);

        if (root is null)
        {
            return;
        }

        var typeDeclaration = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
            .FirstAncestorOrSelf<TypeDeclarationSyntax>();

        if (typeDeclaration is null)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Make type public",
                createChangedDocument: cancellationToken => MakeTypePublicAsync(context.Document, diagnostic, cancellationToken),
                equivalenceKey: "MakeMediatorRegistrationTypePublic"),
            diagnostic);
    }

    private static async Task<Document> MakeTypePublicAsync(
        Document document,
        Diagnostic diagnostic,
        CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        if (root is null)
        {
            return document;
        }

        var targetDeclaration = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
            .FirstAncestorOrSelf<TypeDeclarationSyntax>();

        if (targetDeclaration is null)
        {
            return document;
        }

        var declarations = targetDeclaration.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().ToArray();
        var annotations = declarations.ToDictionary(
            static declaration => declaration,
            static _ => new SyntaxAnnotation());
        var updatedRoot = root.ReplaceNodes(
            declarations,
            (original, _) => original.WithAdditionalAnnotations(annotations[original]));
        for (var index = declarations.Length - 1; index >= 0; index--)
        {
            var currentDeclaration = updatedRoot.GetAnnotatedNodes(annotations[declarations[index]])
                .OfType<TypeDeclarationSyntax>()
                .SingleOrDefault();
            if (currentDeclaration is null)
            {
                continue;
            }

            updatedRoot = updatedRoot.ReplaceNode(currentDeclaration, MakeDeclarationPublic(currentDeclaration));
        }

        return document.WithSyntaxRoot(updatedRoot);
    }

    private static TypeDeclarationSyntax MakeDeclarationPublic(TypeDeclarationSyntax declaration)
    {
        var filteredModifiers = declaration.Modifiers
            .Where(
                static token => !token.IsKind(SyntaxKind.PublicKeyword)
                                && !token.IsKind(SyntaxKind.InternalKeyword)
                                && !token.IsKind(SyntaxKind.PrivateKeyword)
                                && !token.IsKind(SyntaxKind.ProtectedKeyword)
                                && !token.IsKind(SyntaxKind.FileKeyword))
            .ToArray();
        var publicToken = SyntaxFactory.Token(SyntaxKind.PublicKeyword)
            .WithTrailingTrivia(SyntaxFactory.Space);
        var modifiers = SyntaxFactory.TokenList(
            Enumerable.Repeat(publicToken, 1).Concat(filteredModifiers));

        return declaration
            .WithModifiers(modifiers)
            .WithAdditionalAnnotations(Formatter.Annotation);
    }
}
