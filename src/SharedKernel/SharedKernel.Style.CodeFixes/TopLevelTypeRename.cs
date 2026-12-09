using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Rename;

namespace SharedKernel.CodeFixes;

/// <summary>
/// Registers a fix that renames the top-level type a naming diagnostic points at, and every reference to it in the solution.
/// The code-fix packages link this one source file and each passes its own naming rule.
/// </summary>
internal static class TopLevelTypeRename
{
    /// <summary>
    /// Offers the rename unless the diagnostic is not on a top-level type or the namespace already holds a type with the new name.
    /// </summary>
    /// <param name="context">The code-fix context of the diagnostic.</param>
    /// <param name="diagnostic">The naming diagnostic, located on the type identifier.</param>
    /// <param name="createName">Returns the compliant name for the current type name.</param>
    /// <param name="equivalenceKeyPrefix">The prefix that, with the new name, identifies the code action.</param>
    public static async Task Register(
        CodeFixContext context,
        Diagnostic diagnostic,
        Func<string, string> createName,
        string equivalenceKeyPrefix)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var semanticModel = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || semanticModel is null)
        {
            return;
        }

        var targetNode = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        if (targetNode.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } typeDeclaration
            || semanticModel.GetDeclaredSymbol(typeDeclaration, context.CancellationToken) is not INamedTypeSymbol { ContainingType: null } typeSymbol)
        {
            return;
        }

        var updatedName = createName(typeSymbol.Name);
        if (typeSymbol.ContainingNamespace.GetTypeMembers(updatedName, typeSymbol.Arity).Length != 0)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: $"Rename to '{updatedName}'",
                createChangedSolution: cancellationToken => Renamer.RenameSymbolAsync(
                    context.Document.Project.Solution,
                    typeSymbol,
                    new SymbolRenameOptions(),
                    updatedName,
                    cancellationToken),
                equivalenceKey: $"{equivalenceKeyPrefix}:{updatedName}"),
            diagnostic);
    }
}
