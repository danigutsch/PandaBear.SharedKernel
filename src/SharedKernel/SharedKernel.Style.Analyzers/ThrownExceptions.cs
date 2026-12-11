using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Style.Analyzers;

/// <summary>Finds the exceptions that a member body throws directly and does not catch, for SKSTYLE018.</summary>
internal static class ThrownExceptions
{
    /// <summary>Adds the exception types that the operation and its descendants throw and no enclosing catch handles.</summary>
    /// <param name="operation">The operation to search; lambdas and local functions are skipped.</param>
    /// <param name="thrown">The list that receives the thrown types.</param>
    internal static void Collect(IOperation operation, List<INamedTypeSymbol> thrown)
    {
        if (operation is IAnonymousFunctionOperation or ILocalFunctionOperation)
        {
            return;
        }

        var type = operation switch
        {
            IThrowOperation { Exception: { } exception } => ThrownType(exception),
            IInvocationOperation { TargetMethod: { IsStatic: true, ContainingType: { } container } method } when method.Name.StartsWith("ThrowIf", StringComparison.Ordinal) && DerivesFromException(container) => container,
            _ => null,
        };

        if (type is not null && !IsCaughtInEnclosingTry(operation, type))
        {
            thrown.Add(type);
        }

        foreach (var child in operation.ChildOperations)
        {
            Collect(child, thrown);
        }
    }

    // A throw of a variable or call typed as plain Exception says nothing about the concrete type, so it is skipped.
    private static INamedTypeSymbol? ThrownType(IOperation exception)
    {
        while (exception is IConversionOperation conversion)
        {
            exception = conversion.Operand;
        }

        return exception.Type is INamedTypeSymbol type && (exception is IObjectCreationOperation || !IsSystemException(type))
            ? type
            : null;
    }

    private static bool IsCaughtInEnclosingTry(IOperation operation, INamedTypeSymbol thrown)
    {
        for (var child = operation; child.Parent is { } parent; child = parent)
        {
            if (parent is ITryOperation tryOperation
                && ReferenceEquals(tryOperation.Body, child)
                && tryOperation.Catches.Any(catchClause => CatchHandles(catchClause, thrown)))
            {
                return true;
            }
        }

        return false;
    }

    // A filter handles the throw only when it is a pure type test of the caught variable, for example when (e is IOException or JsonException).
    private static bool CatchHandles(ICatchClauseOperation catchClause, INamedTypeSymbol thrown)
    {
        if (catchClause.ExceptionType is { } caught && !DerivesFromOrEquals(thrown, caught))
        {
            return false;
        }

        return catchClause.Filter switch
        {
            null => true,
            IIsTypeOperation { IsNegated: false, ValueOperand: ILocalReferenceOperation local } isType => IsCatchLocal(catchClause, local) && DerivesFromOrEquals(thrown, isType.TypeOperand),
            IIsPatternOperation { Value: ILocalReferenceOperation local, Pattern: { } pattern } => IsCatchLocal(catchClause, local) && PatternMatches(pattern, thrown),
            _ => false,
        };
    }

    private static bool IsCatchLocal(ICatchClauseOperation catchClause, ILocalReferenceOperation local)
    {
        return catchClause.Locals.Contains(local.Local, SymbolEqualityComparer.Default);
    }

    private static bool PatternMatches(IPatternOperation pattern, INamedTypeSymbol thrown)
    {
        return pattern switch
        {
            IBinaryPatternOperation { OperatorKind: BinaryOperatorKind.Or } binary => PatternMatches(binary.LeftPattern, thrown) || PatternMatches(binary.RightPattern, thrown),
            ITypePatternOperation type => DerivesFromOrEquals(thrown, type.MatchedType),
            IDeclarationPatternOperation declaration => declaration.MatchedType is { } matched && DerivesFromOrEquals(thrown, matched),
            _ => false,
        };
    }

    private static bool IsSystemException(INamedTypeSymbol type)
    {
        return type is { Name: "Exception", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } };
    }

    private static bool DerivesFromException(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (IsSystemException(current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns whether the type is the base type or derives from it.</summary>
    /// <param name="type">The type to test.</param>
    /// <param name="baseType">The candidate base type.</param>
    internal static bool DerivesFromOrEquals(INamedTypeSymbol type, ITypeSymbol baseType)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
            {
                return true;
            }
        }

        return false;
    }
}
