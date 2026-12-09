using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Resolves an expression to the catalogued service it statically names, and to nothing when that is not decided.</summary>
internal sealed class DestinationResolver
{
    private const string RelativeUriParameterName = "relativeUri";

    private readonly ServiceBoundaryCatalog _catalog;
    private readonly ComposedClientName _clientNames;
    private readonly ServiceBoundary _source;
    private readonly ComposedUri _uris;

    /// <summary>Creates a resolver for the project of one service.</summary>
    /// <param name="catalog">The service-boundary catalog.</param>
    /// <param name="source">The service the analyzed project belongs to.</param>
    public DestinationResolver(ServiceBoundaryCatalog catalog, ServiceBoundary source)
    {
        _catalog = catalog;
        _source = source;
        _clientNames = new ComposedClientName(catalog);
        _uris = new ComposedUri(catalog, this);
    }

    /// <summary>Resolves an expression, starting with no local being followed.</summary>
    /// <param name="operation">The expression in a destination position.</param>
    /// <param name="resolutionMode">The position the expression is in.</param>
    /// <returns>The service, or null when the expression names none or its value is not decided.</returns>
    public ServiceBoundary? Resolve(IOperation operation, DestinationResolutionMode resolutionMode) =>
        Resolve(operation, new HashSet<ISymbol>(SymbolEqualityComparer.Default), resolutionMode);

    /// <summary>Resolves an expression while locals are being followed.</summary>
    /// <param name="operation">The expression in a destination position.</param>
    /// <param name="visitedSymbols">The locals already being followed.</param>
    /// <param name="resolutionMode">The position the expression is in.</param>
    /// <returns>The service, or null when the expression names none or its value is not decided.</returns>
    public ServiceBoundary? Resolve(
        IOperation operation,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        if (resolutionMode != DestinationResolutionMode.RequestUri
            && operation is IFieldReferenceOperation fieldReference
            && _catalog.FindConstant(fieldReference.Field) is { } constantOwner)
        {
            return constantOwner;
        }

        if (operation.ConstantValue is { HasValue: true, Value: string constantString }
            && FindConstantText(constantString, resolutionMode) is { } textOwner)
        {
            return textOwner;
        }

        return operation switch
        {
            IConversionOperation conversion => Resolve(conversion.Operand, visitedSymbols, resolutionMode),
            IParenthesizedOperation parenthesized => Resolve(parenthesized.Operand, visitedSymbols, resolutionMode),
            IArgumentOperation argument => Resolve(argument.Value, visitedSymbols, resolutionMode),
            IInterpolationOperation interpolation => Resolve(interpolation.Expression, visitedSymbols, resolutionMode),
            ILocalReferenceOperation localReference => LocalDefinitions.Follow(
                localReference,
                visitedSymbols,
                unresolved: null,
                initializer => Resolve(initializer, visitedSymbols, resolutionMode)),
            IObjectCreationOperation objectCreation => ResolveCreation(objectCreation, visitedSymbols, resolutionMode),
            IInterpolatedStringOperation interpolatedString => ResolveComposed(interpolatedString, visitedSymbols, resolutionMode),
            IBinaryOperation binary => ResolveBinary(binary, visitedSymbols, resolutionMode),
            IConditionalOperation conditional => ResolveConditional(conditional, visitedSymbols, resolutionMode),
            ICoalesceOperation coalesce => ResolveCoalesce(coalesce, visitedSymbols, resolutionMode),
            _ => null,
        };
    }

    private ServiceBoundary? FindConstantText(string value, DestinationResolutionMode resolutionMode)
    {
        return resolutionMode == DestinationResolutionMode.NamedClient
            ? _catalog.FindClientName(value)
            : _uris.FindAbsoluteUriHost(value);
    }

    private ServiceBoundary? ResolveComposed(
        IOperation operation,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        return resolutionMode == DestinationResolutionMode.NamedClient
            ? _clientNames.Resolve(operation, visitedSymbols)
            : _uris.Resolve(operation, visitedSymbols);
    }

    private ServiceBoundary? ResolveBinary(
        IBinaryOperation binary,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        return binary.Type?.SpecialType == SpecialType.System_String
            ? ResolveComposed(binary, visitedSymbols, resolutionMode)
            : Resolve(binary.LeftOperand, visitedSymbols, resolutionMode)
                ?? Resolve(binary.RightOperand, visitedSymbols, resolutionMode);
    }

    private ServiceBoundary? ResolveConditional(
        IConditionalOperation conditional,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        if (conditional.Condition.ConstantValue is not { HasValue: true, Value: bool condition })
        {
            return ResolveBranches(conditional.WhenTrue, conditional.WhenFalse, visitedSymbols, resolutionMode);
        }

        var reachable = condition ? conditional.WhenTrue : conditional.WhenFalse;
        return reachable is null ? null : Resolve(reachable, visitedSymbols, resolutionMode);
    }

    private ServiceBoundary? ResolveCoalesce(
        ICoalesceOperation coalesce,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        return StaticValues.IsNull(coalesce.Value, visitedSymbols) is bool isNull
            ? Resolve(isNull ? coalesce.WhenNull : coalesce.Value, visitedSymbols, resolutionMode)
            : ResolveBranches(coalesce.Value, coalesce.WhenNull, visitedSymbols, resolutionMode);
    }

    // Either branch may run: another service in any branch is a destination, and the own service only when no branch names another.
    private ServiceBoundary? ResolveBranches(
        IOperation first,
        IOperation? second,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        var firstDestination = Resolve(first, visitedSymbols, resolutionMode);
        if (firstDestination is not null && !ReferenceEquals(firstDestination, _source))
        {
            return firstDestination;
        }

        var secondDestination = second is null ? null : Resolve(second, visitedSymbols, resolutionMode);
        return secondDestination ?? firstDestination;
    }

    private ServiceBoundary? ResolveCreation(
        IObjectCreationOperation objectCreation,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        if (HttpSymbols.IsUriType(objectCreation.Type))
        {
            return ResolveUriCreation(objectCreation, visitedSymbols, resolutionMode);
        }

        return HttpSymbols.IsHttpRequestMessageType(objectCreation.Type)
            ? ResolveRequestMessage(objectCreation, visitedSymbols, resolutionMode)
            : null;
    }

    private ServiceBoundary? ResolveUriCreation(
        IObjectCreationOperation objectCreation,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        if (StaticValues.IsRelativeKindUri(objectCreation))
        {
            return null;
        }

        var relativeUriArgument = objectCreation.Arguments.FirstOrDefault(static argument =>
            string.Equals(argument.Parameter?.Name, RelativeUriParameterName, StringComparison.Ordinal));
        return relativeUriArgument is null
            ? ResolveFirstArgument(objectCreation, static _ => true, visitedSymbols, resolutionMode)
            : ResolveCombinedUri(objectCreation, relativeUriArgument, visitedSymbols, resolutionMode);
    }

    // new Uri(baseUri, relativeUri): an absolute relative part replaces the base; only a decidedly relative part keeps its authority.
    private ServiceBoundary? ResolveCombinedUri(
        IObjectCreationOperation objectCreation,
        IArgumentOperation relativeUriArgument,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        var overrideDestination = Resolve(relativeUriArgument.Value, visitedSymbols, DestinationResolutionMode.RequestUri);
        if (overrideDestination is not null)
        {
            return overrideDestination;
        }

        if (StaticValues.IsBaseRelativeUri(relativeUriArgument.Value, visitedSymbols) is not true)
        {
            return null;
        }

        var baseUriArgument = objectCreation.Arguments.FirstOrDefault(static argument =>
            HttpSymbols.IsUriType(argument.Parameter?.Type));
        return baseUriArgument is null
            ? null
            : Resolve(baseUriArgument.Value, visitedSymbols, resolutionMode);
    }

    // An initializer that sets RequestUri replaces the constructor argument, whatever it resolves to.
    private ServiceBoundary? ResolveRequestMessage(
        IObjectCreationOperation objectCreation,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        var initializedUri = objectCreation.Initializer?.ChildOperations
            .OfType<IAssignmentOperation>()
            .FirstOrDefault(static assignment => HttpSymbols.IsHttpRequestUri(assignment.Target));
        return initializedUri is not null
            ? Resolve(initializedUri.Value, visitedSymbols, resolutionMode)
            : ResolveFirstArgument(
                objectCreation,
                static argument => HttpSymbols.IsRequestUriParameter(argument.Parameter),
                visitedSymbols,
                resolutionMode);
    }

    private ServiceBoundary? ResolveFirstArgument(
        IObjectCreationOperation objectCreation,
        Func<IArgumentOperation, bool> isCandidate,
        ISet<ISymbol> visitedSymbols,
        DestinationResolutionMode resolutionMode)
    {
        foreach (var argument in objectCreation.Arguments)
        {
            if (isCandidate(argument) && Resolve(argument.Value, visitedSymbols, resolutionMode) is { } destination)
            {
                return destination;
            }
        }

        return null;
    }
}
