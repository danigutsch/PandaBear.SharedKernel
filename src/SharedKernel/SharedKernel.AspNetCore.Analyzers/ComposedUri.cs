using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Resolves a URI built from parts by its authority alone; resource names in a path, query or fragment do not count.</summary>
/// <param name="catalog">The service-boundary catalog.</param>
/// <param name="resolver">Resolves a part that is not text to the service it names.</param>
internal sealed class ComposedUri(ServiceBoundaryCatalog catalog, DestinationResolver resolver)
{
    private static readonly char[] AuthorityTerminators = ['/', '?', '#'];

    /// <summary>Finds the service that the host of an absolute URI names.</summary>
    /// <param name="value">The URI text.</param>
    /// <returns>The service, or null for a relative URI or a host that is no catalogued resource.</returns>
    public ServiceBoundary? FindAbsoluteUriHost(string value)
    {
        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            ? catalog.FindHost(uri.Host)
            : null;
    }

    /// <summary>Resolves a concatenated or interpolated URI to the service its authority names.</summary>
    /// <param name="operation">The composed string.</param>
    /// <param name="visitedSymbols">The locals already being followed.</param>
    /// <returns>The service, or null when the authority has a runtime part or names no catalogued service.</returns>
    public ServiceBoundary? Resolve(IOperation operation, ISet<ISymbol> visitedSymbols)
    {
        var candidate = new StringBuilder();
        var resolution = Append(operation, candidate, visitedSymbols);
        return resolution.IsDecided
            ? resolution.Destination
            : FindAbsoluteUriHost(candidate.ToString());
    }

    private UriResolution Append(IOperation operation, StringBuilder candidate, ISet<ISymbol> visitedSymbols)
    {
        switch (operation)
        {
            case IBinaryOperation binary:
                var leftResolution = Append(binary.LeftOperand, candidate, visitedSymbols);
                return leftResolution.IsDecided
                    ? leftResolution
                    : Append(binary.RightOperand, candidate, visitedSymbols);
            case IInterpolatedStringOperation interpolatedString:
                return AppendParts(interpolatedString, candidate, visitedSymbols);
            case ILocalReferenceOperation localReference:
                return LocalDefinitions.Follow(
                    localReference,
                    visitedSymbols,
                    UriResolution.Unresolved,
                    initializer => Append(initializer, candidate, visitedSymbols));
            case IInterpolationOperation { Alignment: null, FormatString: null } interpolation:
                return Append(interpolation.Expression, candidate, visitedSymbols);
            case IInterpolationOperation:
                return UriResolution.Unresolved;
            default:
                return TryAppendLeaf(operation, candidate, visitedSymbols)
                    ? ResolveCompletedAuthority(candidate)
                    : UriResolution.Unresolved;
        }
    }

    private UriResolution AppendParts(
        IInterpolatedStringOperation interpolatedString,
        StringBuilder candidate,
        ISet<ISymbol> visitedSymbols)
    {
        foreach (var part in interpolatedString.Parts)
        {
            var partResolution = Append(part, candidate, visitedSymbols);
            if (partResolution.IsDecided)
            {
                return partResolution;
            }
        }

        return UriResolution.Pending;
    }

    private bool TryAppendLeaf(IOperation operation, StringBuilder candidate, ISet<ISymbol> visitedSymbols)
    {
        if (operation is IInterpolatedStringTextOperation { Text.ConstantValue: { HasValue: true, Value: string text } })
        {
            candidate.Append(text);
            return true;
        }

        if (operation.ConstantValue is { HasValue: true, Value: string constantValue })
        {
            candidate.Append(constantValue);
            return true;
        }

        var destination = resolver.Resolve(operation, visitedSymbols, DestinationResolutionMode.NamedClient);
        if (destination is null)
        {
            return false;
        }

        candidate.Append(destination.PrimaryResource);
        return true;
    }

    // The authority is complete once the text after "://" reaches a path, query or fragment; later parts cannot change the host.
    private UriResolution ResolveCompletedAuthority(StringBuilder candidate)
    {
        var value = candidate.ToString();
        var schemeSeparator = value.IndexOf("://", StringComparison.Ordinal);
        if (schemeSeparator < 0)
        {
            return UriResolution.Pending;
        }

        var authorityEnd = value.IndexOfAny(AuthorityTerminators, schemeSeparator + 3);
        return authorityEnd < 0
            ? UriResolution.Pending
            : UriResolution.Decided(FindAbsoluteUriHost(value.Substring(0, authorityEnd)));
    }
}
