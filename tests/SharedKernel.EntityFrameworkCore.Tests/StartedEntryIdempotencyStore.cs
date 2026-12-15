using SharedKernel.Idempotency;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A store that reports every operation as held by a concurrent, unfinished attempt.</summary>
internal sealed class StartedEntryIdempotencyStore : IIdempotencyStore
{
    /// <inheritdoc />
    public async ValueTask<IdempotencyStartResult> TryStart(IdempotencyOperation operation, DateTimeOffset startedAt, TimeSpan? lockDuration, CancellationToken ct) =>
        await TryStart(operation, startedAt, lockDuration, retentionOwner: null, ct);

    /// <inheritdoc />
    public ValueTask<IdempotencyStartResult> TryStart(
        IdempotencyOperation operation, DateTimeOffset startedAt, TimeSpan? lockDuration, string? retentionOwner, CancellationToken ct) =>
        ValueTask.FromResult(IdempotencyStartResult.AlreadyStarted(new IdempotencyEntry(operation, IdempotencyEntryState.Started, startedAt, null, null)));

    /// <inheritdoc />
    public ValueTask Complete(IdempotencyOperation operation, DateTimeOffset completedAt, string? resultFingerprint, CancellationToken ct) =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public ValueTask StageCompletion(IdempotencyOperation operation, DateTimeOffset completedAt, string? resultFingerprint, CancellationToken ct) =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public ValueTask<IdempotencyEntry?> Get(IdempotencyOperation operation, CancellationToken ct) => throw new NotSupportedException();
}
