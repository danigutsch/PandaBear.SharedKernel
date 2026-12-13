using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Style.CodeFixes;

/// <summary>
/// Finds calls that rely on the default value of a parameter, which stop compiling when the default is removed.
/// </summary>
internal static class OmittedArgumentCalls
{
    /// <summary>
    /// Returns whether a call in the solution can rely on the default value of a method or constructor parameter. A reference that
    /// cannot be read as a call with every argument counts as one that can.
    /// </summary>
    internal static async Task<bool> CanExist(Solution solution, IParameterSymbol parameter, CancellationToken cancellationToken)
    {
        if (parameter.ContainingSymbol is not IMethodSymbol method)
        {
            return true;
        }

        var referencedSymbols = await SymbolFinder.FindReferencesAsync(method, solution, cancellationToken).ConfigureAwait(false);
        foreach (var location in referencedSymbols.SelectMany(static referencedSymbol => referencedSymbol.Locations))
        {
            if (!location.Location.IsInSource)
            {
                return true;
            }

            var semanticModel = await location.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
            var root = await location.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
            var reference = root?.FindNode(location.Location.SourceSpan, getInnermostNodeForTie: true);
            if (semanticModel is null
                || reference is null
                || (OmitsArgument(semanticModel, reference, method, parameter.Ordinal, cancellationToken) ?? location.IsImplicit))
            {
                return true;
            }
        }

        return false;
    }

    // Returns null for a reference that is no call, such as a method group or a nameof.
    private static bool? OmitsArgument(SemanticModel semanticModel, SyntaxNode reference, IMethodSymbol method, int ordinal, CancellationToken cancellationToken)
    {
        foreach (var node in reference.AncestorsAndSelf())
        {
            if (node is StatementSyntax or MemberDeclarationSyntax)
            {
                return null;
            }

            var (target, arguments) = semanticModel.GetOperation(node, cancellationToken) switch
            {
                IInvocationOperation invocation => (invocation.TargetMethod, invocation.Arguments),
                IObjectCreationOperation creation => (creation.Constructor, creation.Arguments),
                _ => (null, default),
            };
            if (SymbolEqualityComparer.Default.Equals(target?.OriginalDefinition, method))
            {
                return arguments.Any(argument => argument.ArgumentKind == ArgumentKind.DefaultValue && argument.Parameter?.Ordinal == ordinal);
            }
        }

        return null;
    }
}
