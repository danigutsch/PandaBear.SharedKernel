using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Finds the one <c>TimeProvider</c> that code at a position can use, for the fixes of SKSTYLE014 and SKSTYLE028.</summary>
internal static class TimeProviderInScope
{
    /// <summary>
    /// Returns an expression that names the only non-nullable <c>TimeProvider</c> local, parameter, field, or readable property
    /// in scope at the position, or <see langword="null"/> when there is none, more than one, or the name binds to something else.
    /// </summary>
    /// <param name="model">The semantic model of the document.</param>
    /// <param name="position">The position where the provider is used.</param>
    internal static ExpressionSyntax? Find(SemanticModel model, int position)
    {
        var providers = model.LookupSymbols(position).Where(static symbol => IsProvider(symbol)).ToArray();
        if (providers.Length != 1)
        {
            return null;
        }

        var provider = providers[0];
        var name = SyntaxFacts.GetKeywordKind(provider.Name) == SyntaxKind.None ? provider.Name : "@" + provider.Name;
        var receiver = SyntaxFactory.ParseExpression(name);
        var bound = model.GetSpeculativeSymbolInfo(position, receiver, SpeculativeBindingOption.BindAsExpression).Symbol;
        return SymbolEqualityComparer.Default.Equals(bound, provider) ? receiver : null;
    }

    private static bool IsProvider(ISymbol symbol)
    {
        var type = symbol switch
        {
            ILocalSymbol local => local.Type,
            IParameterSymbol parameter => parameter.Type,
            IFieldSymbol field => field.Type,
            IPropertySymbol { GetMethod: not null, IsIndexer: false } property => property.Type,
            _ => null,
        };
        if (type?.NullableAnnotation == NullableAnnotation.Annotated)
        {
            return false;
        }

        for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == "System.TimeProvider")
            {
                return true;
            }
        }

        return false;
    }
}
