namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>
/// In-memory idempotency store with the claim rules of a durable store: the first start wins, a completed entry or an
/// unexpired started entry is returned as already started, and an expired started entry is restarted.
/// </summary>
internal sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private readonly Dictionary<IdempotencyOperation, IdempotencyEntry> entries = [];
    private readonly Lock gate = new();

    /// <summary>Gets how many times Complete was called.</summary>
    public int CompleteCallCount { get; private set; }

    /// <summary>Stores an entry as it is, replacing any entry of the same operation.</summary>
    /// <param name="entry">The entry to store.</param>
    public void Seed(IdempotencyEntry entry)
    {
        lock (gate)
        {
            entries[entry.Operation] = entry;
        }
    }

    /// <inheritdoc />
    public async ValueTask<IdempotencyStartResult> TryStart(
        IdempotencyOperation operation, DateTimeOffset startedAt, TimeSpan? lockDuration, CancellationToken ct) =>
        await TryStart(operation, startedAt, lockDuration, retentionOwner: null, ct);

    /// <inheritdoc />
    public ValueTask<IdempotencyStartResult> TryStart(
        IdempotencyOperation operation, DateTimeOffset startedAt, TimeSpan? lockDuration, string? retentionOwner, CancellationToken ct)
    {
        lock (gate)
        {
            if (entries.TryGetValue(operation, out var existing)
                && (existing.State == IdempotencyEntryState.Completed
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
        lock (gate)
        {
            CompleteCallCount++;
            entries[operation] = entries[operation] with
            {
                State = IdempotencyEntryState.Completed,
                CompletedAt = completedAt,
                ResultFingerprint = resultFingerprint,
            };
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask StageCompletion(
        IdempotencyOperation operation, DateTimeOffset completedAt, string? resultFingerprint, CancellationToken ct) =>
        throw new InvalidOperationException("The runner persists completions through Complete.");

    /// <inheritdoc />
    public ValueTask<IdempotencyEntry?> Get(IdempotencyOperation operation, CancellationToken ct)
    {
        lock (gate)
        {
            return ValueTask.FromResult(entries.GetValueOrDefault(operation));
        }
    }
}
