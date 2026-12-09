using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Resolves a named-client name built from static parts; any runtime part leaves it unresolved.</summary>
/// <param name="catalog">The service-boundary catalog.</param>
internal sealed class ComposedClientName(ServiceBoundaryCatalog catalog)
{
    /// <summary>Resolves a concatenated or interpolated client name to the service whose resource name it equals.</summary>
    /// <param name="operation">The composed string.</param>
    /// <param name="visitedSymbols">The locals already being followed.</param>
    /// <returns>The service, or null when a part is not static or the name is no resource name.</returns>
    public ServiceBoundary? Resolve(IOperation operation, ISet<ISymbol> visitedSymbols)
    {
        var candidate = new StringBuilder();
        return TryAppend(operation, candidate, visitedSymbols)
            ? catalog.FindClientName(candidate.ToString())
            : null;
    }

    private bool TryAppend(IOperation operation, StringBuilder candidate, ISet<ISymbol> visitedSymbols)
    {
        if (operation.ConstantValue is { HasValue: true, Value: string constantValue })
        {
            candidate.Append(constantValue);
            return true;
        }

        return operation switch
        {
            IConversionOperation conversion => TryAppend(conversion.Operand, candidate, visitedSymbols),
            IParenthesizedOperation parenthesized => TryAppend(parenthesized.Operand, candidate, visitedSymbols),
            IBinaryOperation binary when binary.Type?.SpecialType == SpecialType.System_String =>
                TryAppend(binary.LeftOperand, candidate, visitedSymbols)
                && TryAppend(binary.RightOperand, candidate, visitedSymbols),
            IInterpolatedStringOperation interpolatedString =>
                interpolatedString.Parts.All(part => TryAppend(part, candidate, visitedSymbols)),
            IInterpolatedStringContentOperation content => TryAppendContent(content, candidate, visitedSymbols),
            IFieldReferenceOperation fieldReference => TryAppendResourceConstant(fieldReference.Field, candidate),
            ILocalReferenceOperation localReference => LocalDefinitions.Follow(
                localReference,
                visitedSymbols,
                unresolved: false,
                initializer => TryAppend(initializer, candidate, visitedSymbols)),
            _ => false,
        };
    }

    // An aligned or formatted interpolation does not yield the exact value, so it is not followed.
    private bool TryAppendContent(IInterpolatedStringContentOperation content, StringBuilder candidate, ISet<ISymbol> visitedSymbols)
    {
        if (content is IInterpolatedStringTextOperation { Text.ConstantValue: { HasValue: true, Value: string text } })
        {
            candidate.Append(text);
            return true;
        }

        return content is IInterpolationOperation { Alignment: null, FormatString: null } interpolation
            && TryAppend(interpolation.Expression, candidate, visitedSymbols);
    }

    private bool TryAppendResourceConstant(IFieldSymbol field, StringBuilder candidate)
    {
        var owner = catalog.FindConstant(field);
        if (owner is null)
        {
            return false;
        }

        candidate.Append(owner.PrimaryResource);
        return true;
    }
}
