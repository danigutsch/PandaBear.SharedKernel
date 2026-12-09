using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Finds the value a local definitely holds where it is used, and refuses to guess otherwise.</summary>
internal static class LocalDefinitions
{
    /// <summary>Follows a local to its reaching definition once; a local already being followed is unresolved.</summary>
    /// <typeparam name="T">The result of resolving the definition.</typeparam>
    /// <param name="localReference">The reference to follow.</param>
    /// <param name="visitedSymbols">The locals already being followed.</param>
    /// <param name="unresolved">The result when the local has no definite value.</param>
    /// <param name="resolve">Resolves the reaching definition.</param>
    /// <returns>The resolved result, or <paramref name="unresolved"/>.</returns>
    public static T Follow<T>(
        ILocalReferenceOperation localReference,
        ISet<ISymbol> visitedSymbols,
        T unresolved,
        Func<IOperation, T> resolve)
    {
        if (!visitedSymbols.Add(localReference.Local))
        {
            return unresolved;
        }

        try
        {
            return TryGetReachingInitializer(localReference, out var initializer)
                && initializer is not null
                    ? resolve(initializer)
                    : unresolved;
        }
        finally
        {
            visitedSymbols.Remove(localReference.Local);
        }
    }

    private static bool TryGetReachingInitializer(
        ILocalReferenceOperation localReference,
        out IOperation? initializer)
    {
        var definition = new ReachingDefinition();
        FindReachingInitializer(GetRoot(localReference), localReference, definition);
        initializer = definition.Initializer;
        return !definition.IsAmbiguous && initializer is not null;
    }

    private static IOperation GetRoot(IOperation operation)
    {
        var root = operation;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        return root;
    }

    private static void FindReachingInitializer(
        IOperation operation,
        ILocalReferenceOperation localReference,
        ReachingDefinition definition)
    {
        var local = localReference.Local;
        if (operation is IVariableDeclaratorOperation declarator
            && SymbolEqualityComparer.Default.Equals(declarator.Symbol, local))
        {
            definition.Define(declarator.Initializer?.Value);
        }
        else if (operation.Syntax.SpanStart < localReference.Syntax.SpanStart
            && !IsAssignmentThroughReference(operation, localReference)
            && IsWriteToLocal(operation, localReference))
        {
            if (IsDefiniteAssignment(operation, localReference, out var value))
            {
                definition.Define(value);
            }
            else
            {
                definition.Invalidate();
            }
        }

        foreach (var child in operation.ChildOperations)
        {
            FindReachingInitializer(child, localReference, definition);
        }
    }

    // An unconditional statement "local = value;" in a block that encloses the reference, whose value does not read the reference.
    private static bool IsDefiniteAssignment(
        IOperation operation,
        ILocalReferenceOperation localReference,
        out IOperation? value)
    {
        if (operation is ISimpleAssignmentOperation assignment
            && assignment.Target is ILocalReferenceOperation assignedLocal
            && SymbolEqualityComparer.Default.Equals(assignedLocal.Local, localReference.Local)
            && !assignment.Value.Syntax.Span.Contains(localReference.Syntax.Span)
            && assignment.Parent is IExpressionStatementOperation expressionStatement
            && expressionStatement.Parent is IBlockOperation assignmentBlock
            && IsOperationAncestor(assignmentBlock, localReference))
        {
            value = assignment.Value;
            return true;
        }

        value = null;
        return false;
    }

    // A reference inside an assignment target, such as the receiver of "((T)alias).RequestUri = value", is the write being
    // examined, not an earlier write to the alias. A cast or parenthesis moves the assignment start before the reference.
    private static bool IsAssignmentThroughReference(IOperation operation, ILocalReferenceOperation localReference)
    {
        return operation is IAssignmentOperation assignment
            && assignment.Target.Syntax.Span.Contains(localReference.Syntax.Span);
    }

    private static bool IsOperationAncestor(IOperation candidate, IOperation operation)
    {
        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (ReferenceEquals(parent, candidate))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsWriteToLocal(IOperation operation, ILocalReferenceOperation localReference)
    {
        return IsWholeLocalWrite(operation, localReference.Local)
            || (operation is IAssignmentOperation assignment
                && IsHttpRequestUriMutationOfLocal(assignment.Target, localReference));
    }

    private static bool IsWholeLocalWrite(IOperation operation, ILocalSymbol local)
    {
        return operation switch
        {
            IAssignmentOperation assignment =>
                assignment.Target is ILocalReferenceOperation assignedLocal
                    && SymbolEqualityComparer.Default.Equals(assignedLocal.Local, local),
            IIncrementOrDecrementOperation incrementOrDecrement => ContainsLocalReference(incrementOrDecrement.Target, local),
            IArgumentOperation argument when argument.Parameter?.RefKind is RefKind.Ref or RefKind.Out => ContainsLocalReference(argument.Value, local),
            _ => false
        };
    }

    private static bool IsHttpRequestUriMutationOfLocal(
        IOperation target,
        ILocalReferenceOperation localReference)
    {
        return target is IPropertyReferenceOperation { Instance: not null } propertyReference
            && HttpSymbols.IsHttpRequestUri(propertyReference)
            && ReferencesLocalOrDefiniteAlias(
                propertyReference.Instance,
                localReference,
                new HashSet<ISymbol>(SymbolEqualityComparer.Default));
    }

    private static bool ReferencesLocalOrDefiniteAlias(
        IOperation operation,
        ILocalReferenceOperation targetReference,
        ISet<ISymbol> visitedAliases)
    {
        if (operation is IConversionOperation conversion)
        {
            return ReferencesLocalOrDefiniteAlias(conversion.Operand, targetReference, visitedAliases);
        }

        if (operation is IParenthesizedOperation parenthesized)
        {
            return ReferencesLocalOrDefiniteAlias(parenthesized.Operand, targetReference, visitedAliases);
        }

        if (operation is not ILocalReferenceOperation candidateReference)
        {
            return false;
        }

        if (SymbolEqualityComparer.Default.Equals(candidateReference.Local, targetReference.Local))
        {
            return IsSameLocalGeneration(candidateReference, targetReference);
        }

        return Follow(
            candidateReference,
            visitedAliases,
            unresolved: false,
            initializer => ReferencesLocalOrDefiniteAlias(initializer, targetReference, visitedAliases));
    }

    private static bool IsSameLocalGeneration(
        ILocalReferenceOperation capturedReference,
        ILocalReferenceOperation currentReference)
    {
        return !ContainsWholeLocalWriteBetween(
            GetRoot(currentReference),
            currentReference.Local,
            capturedReference.Syntax.SpanStart,
            currentReference.Syntax.SpanStart);
    }

    private static bool ContainsWholeLocalWriteBetween(
        IOperation operation,
        ILocalSymbol local,
        int startPosition,
        int endPosition)
    {
        if (operation.Syntax.SpanStart > startPosition
            && operation.Syntax.SpanStart < endPosition
            && IsWholeLocalWrite(operation, local))
        {
            return true;
        }

        return operation.ChildOperations.Any(child => ContainsWholeLocalWriteBetween(
            child,
            local,
            startPosition,
            endPosition));
    }

    private static bool ContainsLocalReference(IOperation operation, ILocalSymbol local)
    {
        if (operation is ILocalReferenceOperation localReference
            && SymbolEqualityComparer.Default.Equals(localReference.Local, local))
        {
            return true;
        }

        return operation.ChildOperations.Any(child => ContainsLocalReference(child, local));
    }
}
