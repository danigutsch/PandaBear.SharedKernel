namespace SharedKernel.Testing.Idempotency;

/// <summary>The registered failures and cancellations of the in-memory store. The store guards it with its own lock.</summary>
internal sealed class InjectedBehaviors
{
    private readonly List<InjectedBehavior> behaviors = [];

    /// <summary>Registers a behavior for <paramref name="operation"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation"/> is undefined.</exception>
    internal void Add(IdempotencyStoreOperation operation, Exception? exception, bool once)
    {
        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "The operation is not defined.");
        }

        behaviors.Add(new InjectedBehavior(operation, exception, once));
    }

    /// <summary>Removes every registered behavior.</summary>
    internal void Clear() => behaviors.Clear();

    /// <summary>Returns the first behavior of <paramref name="operation"/>, removing it when it applies once, or <see langword="null"/>.</summary>
    internal InjectedBehavior? Take(IdempotencyStoreOperation operation)
    {
        var index = behaviors.FindIndex(candidate => candidate.Operation == operation);
        if (index < 0)
        {
            return null;
        }

        var behavior = behaviors[index];
        if (behavior.Once)
        {
            behaviors.RemoveAt(index);
        }

        return behavior;
    }
}
