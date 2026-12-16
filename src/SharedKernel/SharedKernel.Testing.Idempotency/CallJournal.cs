namespace SharedKernel.Testing.Idempotency;

/// <summary>The calls that the in-memory store received, with the failures and cancellations that its calls throw.</summary>
internal sealed class CallJournal
{
    private readonly List<RecordedIdempotencyCall> calls = [];
    private readonly InjectedBehaviors behaviors = new();
    private readonly Lock gate = new();

    /// <summary>Returns the calls received so far, in call order.</summary>
    internal IReadOnlyList<RecordedIdempotencyCall> Snapshot()
    {
        lock (gate)
        {
            return [.. calls];
        }
    }

    /// <summary>Counts the recorded calls of <paramref name="operation"/>.</summary>
    internal int Count(IdempotencyStoreOperation operation)
    {
        lock (gate)
        {
            return calls.Count(call => call.Kind == operation);
        }
    }

    /// <summary>Registers a failure or cancellation for <paramref name="operation"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation"/> is undefined.</exception>
    internal void AddBehavior(IdempotencyStoreOperation operation, Exception? exception, bool once)
    {
        lock (gate)
        {
            behaviors.Add(operation, exception, once);
        }
    }

    /// <summary>Removes every registered failure and cancellation.</summary>
    internal void ClearBehaviors()
    {
        lock (gate)
        {
            behaviors.Clear();
        }
    }

    /// <summary>Records <paramref name="call"/>, then throws when its token is cancelled or a registered behavior applies.</summary>
    /// <exception cref="OperationCanceledException">The token is cancelled, or a cancellation is registered.</exception>
    internal void Begin(RecordedIdempotencyCall call)
    {
        InjectedBehavior? behavior;
        lock (gate)
        {
            calls.Add(call);
            behavior = behaviors.Take(call.Kind);
        }

        call.CancellationToken.ThrowIfCancellationRequested();
        if (behavior is not null)
        {
            throw behavior.Exception ?? new OperationCanceledException("The store cancelled the call.");
        }
    }
}
