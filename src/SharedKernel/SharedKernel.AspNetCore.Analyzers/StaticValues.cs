using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Decides facts about a value only when the code decides them; null means the fact is unknown.</summary>
internal static class StaticValues
{
    private const string UriKindParameterName = "uriKind";
    private const string UriStringParameterName = "uriString";

    /// <summary>Tests whether a URI constructor argument makes a relative URI: <c>new Uri(text, UriKind.Relative)</c>.</summary>
    /// <param name="objectCreation">The creation of a <see cref="Uri"/>.</param>
    /// <returns>True when the URI kind argument is the constant <see cref="UriKind.Relative"/>.</returns>
    public static bool IsRelativeKindUri(IObjectCreationOperation objectCreation)
    {
        return FindArgument(objectCreation, UriKindParameterName)?.Value.ConstantValue is { HasValue: true, Value: int uriKindValue }
            && (UriKind)uriKindValue == UriKind.Relative;
    }

    /// <summary>Tests whether the value is a URI that keeps the authority of the base URI it is combined with.</summary>
    /// <param name="operation">The relative component of a two-argument URI.</param>
    /// <param name="visitedSymbols">The locals already being followed.</param>
    /// <returns>True for a relative reference without its own authority, false for another URI, null when unknown.</returns>
    public static bool? IsBaseRelativeUri(IOperation operation, ISet<ISymbol> visitedSymbols)
    {
        operation = SkipConversions(operation);
        if (operation is IParenthesizedOperation parenthesized)
        {
            return IsBaseRelativeUri(parenthesized.Operand, visitedSymbols);
        }

        if (operation.ConstantValue is { HasValue: true, Value: string value })
        {
            return IsBaseRelativeText(value);
        }

        if (operation is ILocalReferenceOperation localReference)
        {
            return LocalDefinitions.Follow(
                localReference,
                visitedSymbols,
                unresolved: null,
                initializer => IsBaseRelativeUri(initializer, visitedSymbols));
        }

        return operation is IObjectCreationOperation objectCreation && HttpSymbols.IsUriType(objectCreation.Type)
            ? IsBaseRelativeUriCreation(objectCreation, visitedSymbols)
            : null;
    }

    /// <summary>Tests whether the value is null.</summary>
    /// <param name="operation">The value.</param>
    /// <param name="visitedSymbols">The locals already being followed.</param>
    /// <returns>True for a null value, false for a value that cannot be null, null when unknown.</returns>
    public static bool? IsNull(IOperation operation, ISet<ISymbol> visitedSymbols)
    {
        operation = SkipConversions(operation);
        if (operation is IParenthesizedOperation parenthesized)
        {
            return IsNull(parenthesized.Operand, visitedSymbols);
        }

        if (operation.ConstantValue is { HasValue: true } constantValue)
        {
            return constantValue.Value is null;
        }

        if (operation is IFieldReferenceOperation { Field.HasConstantValue: true } fieldReference)
        {
            return fieldReference.Field.ConstantValue is null;
        }

        if (operation is IObjectCreationOperation)
        {
            return false;
        }

        return operation is ILocalReferenceOperation localReference
            ? LocalDefinitions.Follow(
                localReference,
                visitedSymbols,
                unresolved: null,
                initializer => IsNull(initializer, visitedSymbols))
            : null;
    }

    private static IOperation SkipConversions(IOperation operation)
    {
        while (operation is IConversionOperation { IsTryCast: false, OperatorMethod: null } conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    private static bool? IsBaseRelativeText(string value)
    {
        var candidate = value.TrimStart();
        return Uri.TryCreate(value, UriKind.RelativeOrAbsolute, out var uri)
            ? !uri.IsAbsoluteUri
                && !candidate.StartsWith("//", StringComparison.Ordinal)
                && !candidate.StartsWith("\\/", StringComparison.Ordinal)
            : null;
    }

    private static bool? IsBaseRelativeUriCreation(IObjectCreationOperation objectCreation, ISet<ISymbol> visitedSymbols)
    {
        var uriStringArgument = FindArgument(objectCreation, UriStringParameterName);
        if (uriStringArgument is null)
        {
            return null;
        }

        var inferredKind = IsBaseRelativeUri(uriStringArgument.Value, visitedSymbols);
        var uriKindArgument = FindArgument(objectCreation, UriKindParameterName);
        if (uriKindArgument is null)
        {
            return objectCreation.Arguments.Length == 1 ? inferredKind : null;
        }

        return uriKindArgument.Value.ConstantValue is { HasValue: true, Value: int uriKindValue }
            ? (UriKind)uriKindValue switch
            {
                UriKind.Relative when inferredKind is true => true,
                UriKind.Absolute when inferredKind is false => false,
                UriKind.RelativeOrAbsolute => inferredKind,
                _ => null
            }
            : null;
    }

    private static IArgumentOperation? FindArgument(IObjectCreationOperation objectCreation, string parameterName)
    {
        return objectCreation.Arguments.FirstOrDefault(argument =>
            string.Equals(argument.Parameter?.Name, parameterName, StringComparison.Ordinal));
    }
}
