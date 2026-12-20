using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Declares an <c>internal</c> member of a hidden type public, for <c>SKSTYLE032</c>.</summary>
internal static class DeclarePublicCodeFix
{
    /// <summary>Offers the fix where becoming public changes only who the compiler lets in.</summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The SKSTYLE032 diagnostic.</param>
    internal static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var document = context.Document;
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        var modifier = root.FindToken(diagnostic.Location.SourceSpan.Start);
        if (!modifier.IsKind(SyntaxKind.InternalKeyword) || modifier.Parent is not { } node || ChangesBehavior(node, model, context.CancellationToken))
        {
            return;
        }

        // WHY: an accessor cannot repeat its property's accessibility, so a public property's setter drops the modifier.
        var change = node is AccessorDeclarationSyntax
            ? new TextChange(TextSpan.FromBounds(modifier.SpanStart, modifier.GetNextToken().SpanStart), string.Empty)
            : new TextChange(modifier.Span, "public");
        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        var updated = document.WithText(text.WithChanges(change));
        context.RegisterCodeFix(
            CodeAction.Create(
                "Declare the member public",
                _ => Task.FromResult(updated),
                equivalenceKey: StyleDiagnosticIds.InternalMemberOfInternalType),
            diagnostic);
    }

    // A virtual member's overrides must change with it, and a public member can start implementing an interface's default member.
    private static bool ChangesBehavior(SyntaxNode node, SemanticModel model, CancellationToken ct)
    {
        var declared = node is BaseFieldDeclarationSyntax field ? field.Declaration.Variables[0] : node;
        return model.GetDeclaredSymbol(declared, ct) is { } symbol
            && (symbol.IsVirtual
                || symbol.IsAbstract
                || symbol.ContainingType.AllInterfaces.Any(contract => contract.GetMembers(symbol.Name).Length > 0));
    }
}
