using SharedKernel.Idempotency;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Retention purge report that keeps every batch it receives in memory and can also record each removed entry as a history
/// entry through an idempotency store, the way a host records restore-replay history in the purge transaction.
/// </summary>
internal sealed class RecordingPurgeReport
{
    /// <summary>The scope of the history entries that <see cref="RecordingHistoryIn" /> writes.</summary>
    public const string HistoryScope = "purge-history.idempotency.v1";

    /// <summary>The start time of the history entries, later than every cutoff the tests use, so a purge never selects them.</summary>
    public static readonly DateTimeOffset HistoryRecordedAt = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly List<IdempotencyPurgedEntry[]> batches = [];

    /// <summary>The entries of each call, in call order.</summary>
    public IReadOnlyList<IdempotencyPurgedEntry[]> Batches => batches;

    /// <summary>Every reported entry, in report order.</summary>
    public IEnumerable<IdempotencyPurgedEntry> Entries => batches.SelectMany(static batch => batch);

    /// <summary>Returns the history operation that <see cref="RecordingHistoryIn" /> writes for a removed entry.</summary>
    public static IdempotencyOperation HistoryOf(IdempotencyPurgedEntry entry) =>
        new(IdempotencyScope.From(HistoryScope), IdempotencyKey.From(entry.Key));

    /// <summary>Returns the entry a purge is expected to report for the operation and its stored values.</summary>
    public static IdempotencyPurgedEntry Expected(
        IdempotencyOperation operation,
        DateTimeOffset startedAt,
        DateTimeOffset? completedAt,
        string? retentionOwner) =>
        new(operation.Scope.Value, operation.Key.Value, startedAt, completedAt, retentionOwner);

    /// <summary>Keeps the batch in memory.</summary>
    public ValueTask Record(IReadOnlyList<IdempotencyPurgedEntry> entries, CancellationToken ct)
    {
        batches.Add([.. entries]);
        return ValueTask.CompletedTask;
    }

    /// <summary>Returns a report that starts one history entry per removed entry through the store and then keeps the batch.</summary>
    public Func<IReadOnlyList<IdempotencyPurgedEntry>, CancellationToken, ValueTask> RecordingHistoryIn(IIdempotencyStore store) =>
        async (entries, ct) =>
        {
            foreach (var entry in entries)
            {
                var started = await store.TryStart(HistoryOf(entry), HistoryRecordedAt, lockDuration: null, ct);
                started.Started.ShouldBeTrue("every removed entry is recorded once");
            }

            await Record(entries, ct);
        };
}
