using SharedKernel.Idempotency;

namespace SharedKernel.Testing.Idempotency;

/// <summary>
/// In-memory <see cref="IIdempotencyStore" /> and <see cref="IIdempotencyRetentionStore" /> with the claim rules of a durable store, call recording and hooks that make a
/// call fail, cancel or report a competing entry. The first start wins, a completed entry or an unexpired started entry is
/// reported as already started, and an expired started entry is restarted; a started entry without a lock duration never
/// expires. Every call honours a cancelled token before it does anything else.
/// </summary>
public sealed partial class InMemoryIdempotencyStore : IIdempotencyStore, IIdempotencyRetentionStore
{
    private readonly Dictionary<IdempotencyOperation, IdempotencyEntry> entries = [];
    private readonly HashSet<IdempotencyOperation> forcedConflicts = [];
    private readonly List<RecordedIdempotencyCall> calls = [];
    private readonly List<InjectedBehavior> behaviors = [];
    private readonly Lock gate = new();
    private IdempotencyEntryState? nextConflictState;

    /// <summary>Gets the calls received so far, in call order, including calls that were then failed or cancelled.</summary>
    public IReadOnlyList<RecordedIdempotencyCall> Calls
    {
        get
        {
            lock (gate)
            {
                return [.. calls];
            }
        }
    }

    /// <summary>Gets the stored entries in no particular order.</summary>
    public IReadOnlyCollection<IdempotencyEntry> Entries
    {
        get
        {
            lock (gate)
            {
                return [.. entries.Values];
            }
        }
    }

    /// <summary>Gets how many entries are completed.</summary>
    public int CompletedCount
    {
        get
        {
            lock (gate)
            {
                return entries.Values.Count(entry => entry.State == IdempotencyEntryState.Completed);
            }
        }
    }

    /// <summary>Counts the recorded calls of one operation.</summary>
    /// <param name="operation">The store operation to count.</param>
    /// <returns>The number of calls, including failed and cancelled ones.</returns>
    public int CallCount(IdempotencyStoreOperation operation)
    {
        lock (gate)
        {
            return calls.Count(call => call.Kind == operation);
        }
    }

    /// <summary>Stores an entry as it is, replacing any entry of the same operation, without recording a call.</summary>
    /// <param name="entry">The entry to store.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry" /> is <see langword="null" />.</exception>
    public void Seed(IdempotencyEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (gate)
        {
            entries[entry.Operation] = entry;
        }
    }

    /// <summary>Finds the stored entry of an operation without recording a call.</summary>
    /// <param name="operation">The idempotent operation.</param>
    /// <returns>The entry, or <see langword="null" /> when none exists.</returns>
    public IdempotencyEntry? Find(IdempotencyOperation operation)
    {
        lock (gate)
        {
            return entries.GetValueOrDefault(operation);
        }
    }

    /// <summary>Makes every start of the entry's operation report the entry as already started, even when its lock has expired.</summary>
    /// <param name="entry">The competing entry; it is stored and returned by every start and read of its operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry" /> is <see langword="null" />.</exception>
    public void ConflictWith(IdempotencyEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (gate)
        {
            entries[entry.Operation] = entry;
            forcedConflicts.Add(entry.Operation);
        }
    }

    /// <summary>
    /// Makes the next start, whatever its operation, report an entry of that operation in the chosen state as already started,
    /// and stores the entry; later starts of that operation conflict by the usual rules.
    /// </summary>
    /// <param name="existingState">The state of the competing entry.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="existingState" /> is undefined.</exception>
    public void ConflictNext(IdempotencyEntryState existingState = IdempotencyEntryState.Completed)
    {
        if (!Enum.IsDefined(existingState))
        {
            throw new ArgumentOutOfRangeException(nameof(existingState), existingState, "The state is not defined.");
        }

        lock (gate)
        {
            nextConflictState = existingState;
        }
    }

    /// <summary>Makes the next call of an operation throw an exception, once.</summary>
    /// <param name="operation">The operation that fails.</param>
    /// <param name="exception">The exception to throw.</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation" /> is undefined.</exception>
    public void FailNext(IdempotencyStoreOperation operation, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        AddBehavior(operation, exception, once: true);
    }

    /// <summary>Makes every call of an operation throw an exception until <see cref="ClearFailures" />.</summary>
    /// <param name="operation">The operation that fails.</param>
    /// <param name="exception">The exception to throw; the same instance is thrown each time.</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation" /> is undefined.</exception>
    public void FailAlways(IdempotencyStoreOperation operation, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        AddBehavior(operation, exception, once: false);
    }

    /// <summary>
    /// Makes the next call of an operation throw <see cref="OperationCanceledException" /> although the caller's token is not
    /// cancelled, once, as a store whose own timeout or connection was cancelled would.
    /// </summary>
    /// <param name="operation">The operation that is cancelled.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation" /> is undefined.</exception>
    public void CancelNext(IdempotencyStoreOperation operation) =>
        AddBehavior(operation, exception: null, once: true);

    /// <summary>Makes every call of an operation throw <see cref="OperationCanceledException" /> until <see cref="ClearFailures" />.</summary>
    /// <param name="operation">The operation that is cancelled.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation" /> is undefined.</exception>
    public void CancelAlways(IdempotencyStoreOperation operation) =>
        AddBehavior(operation, exception: null, once: false);

    /// <summary>Removes every registered failure and cancellation. Conflicts stay.</summary>
    public void ClearFailures()
    {
        lock (gate)
        {
            behaviors.Clear();
        }
    }

    /// <inheritdoc />
    public async ValueTask<IdempotencyStartResult> TryStart(
        IdempotencyOperation operation, DateTimeOffset startedAt, TimeSpan? lockDuration, CancellationToken ct) =>
        await TryStart(operation, startedAt, lockDuration, retentionOwner: null, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public ValueTask<IdempotencyStartResult> TryStart(
        IdempotencyOperation operation, DateTimeOffset startedAt, TimeSpan? lockDuration, string? retentionOwner, CancellationToken ct)
    {
        Begin(new RecordedIdempotencyCall(IdempotencyStoreOperation.TryStart, operation, startedAt, lockDuration, retentionOwner, null, ct));
        lock (gate)
        {
            if (nextConflictState is { } conflictState)
            {
                nextConflictState = null;
                var competing = new IdempotencyEntry(
                    operation,
                    conflictState,
                    startedAt,
                    conflictState == IdempotencyEntryState.Completed ? startedAt : null,
                    ResultFingerprint: null);
                entries[operation] = competing;
                return ValueTask.FromResult(IdempotencyStartResult.AlreadyStarted(competing));
            }

            if (entries.TryGetValue(operation, out var existing)
                && (forcedConflicts.Contains(operation)
                    || existing.State == IdempotencyEntryState.Completed
                    || lockDuration is null
                    || existing.StartedAt + lockDuration.Value > startedAt))
            {
                return ValueTask.FromResult(IdempotencyStartResult.AlreadyStarted(existing));
            }

            entries[operation] = new IdempotencyEntry(operation, IdempotencyEntryState.Started, startedAt, null, null)
            {
                RetentionOwner = retentionOwner,
            };
            return ValueTask.FromResult(IdempotencyStartResult.StartedNew());
        }
    }

    /// <inheritdoc />
    public ValueTask Complete(
        IdempotencyOperation operation, DateTimeOffset completedAt, string? resultFingerprint, CancellationToken ct)
    {
        Begin(new RecordedIdempotencyCall(IdempotencyStoreOperation.Complete, operation, completedAt, null, null, resultFingerprint, ct));
        Store(operation, completedAt, resultFingerprint);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask StageCompletion(
        IdempotencyOperation operation, DateTimeOffset completedAt, string? resultFingerprint, CancellationToken ct)
    {
        Begin(new RecordedIdempotencyCall(IdempotencyStoreOperation.StageCompletion, operation, completedAt, null, null, resultFingerprint, ct));
        Store(operation, completedAt, resultFingerprint);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask<IdempotencyEntry?> Get(IdempotencyOperation operation, CancellationToken ct)
    {
        Begin(new RecordedIdempotencyCall(IdempotencyStoreOperation.Get, operation, null, null, null, null, ct));
        lock (gate)
        {
            return ValueTask.FromResult(entries.GetValueOrDefault(operation));
        }
    }

    private void Store(IdempotencyOperation operation, DateTimeOffset completedAt, string? resultFingerprint)
    {
        lock (gate)
        {
            var startedAt = entries.TryGetValue(operation, out var existing) ? existing.StartedAt : completedAt;
            entries[operation] = new IdempotencyEntry(operation, IdempotencyEntryState.Completed, startedAt, completedAt, resultFingerprint)
            {
                RetentionOwner = existing?.RetentionOwner,
            };
        }
    }

    private void Begin(RecordedIdempotencyCall call)
    {
        InjectedBehavior? behavior = null;
        lock (gate)
        {
            calls.Add(call);
            var index = behaviors.FindIndex(candidate => candidate.Operation == call.Kind);
            if (index >= 0)
            {
                behavior = behaviors[index];
                if (behavior.Once)
                {
                    behaviors.RemoveAt(index);
                }
            }
        }

        call.CancellationToken.ThrowIfCancellationRequested();
        if (behavior is not null)
        {
            throw behavior.Exception ?? new OperationCanceledException("The store cancelled the call.");
        }
    }

    private void AddBehavior(IdempotencyStoreOperation operation, Exception? exception, bool once)
    {
        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "The operation is not defined.");
        }

        lock (gate)
        {
            behaviors.Add(new InjectedBehavior(operation, exception, once));
        }
    }

    private sealed record InjectedBehavior(IdempotencyStoreOperation Operation, Exception? Exception, bool Once);
}
