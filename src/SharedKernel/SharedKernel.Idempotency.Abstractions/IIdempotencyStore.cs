namespace SharedKernel.Idempotency;

/// <summary>
/// Defines storage-neutral idempotency operations.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Attempts to start processing an idempotent operation.
    /// </summary>
    /// <param name="operation">The idempotent operation.</param>
    /// <param name="startedAt">The time at which processing starts.</param>
    /// <param name="lockDuration">The optional processing lock duration.</param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns>A result indicating whether processing ownership was acquired.</returns>
    ValueTask<IdempotencyStartResult> TryStart(
        IdempotencyOperation operation,
        DateTimeOffset startedAt,
        TimeSpan? lockDuration,
        CancellationToken ct);

    /// <summary>
    /// Attempts to start processing an idempotent operation and records the retention owner of the entry.
    /// </summary>
    /// <param name="operation">The idempotent operation.</param>
    /// <param name="startedAt">The time at which processing starts.</param>
    /// <param name="lockDuration">The optional processing lock duration.</param>
    /// <param name="retentionOwner">
    /// The opaque key of the record that owns the entry for retention purposes, or <see langword="null" /> for none.
    /// </param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns>A result indicating whether processing ownership was acquired.</returns>
    /// <exception cref="NotSupportedException">
    /// Thrown by the default implementation when <paramref name="retentionOwner" /> is not <see langword="null" />,
    /// because a store that predates retention owners cannot record one.
    /// </exception>
    async ValueTask<IdempotencyStartResult> TryStart(
        IdempotencyOperation operation,
        DateTimeOffset startedAt,
        TimeSpan? lockDuration,
        string? retentionOwner,
        CancellationToken ct) => retentionOwner is null
            ? await TryStart(operation, startedAt, lockDuration, ct).ConfigureAwait(false)
            : throw new NotSupportedException(
                $"{GetType().Name} does not record retention owners. Implement the TryStart overload that takes a retention owner.");

    /// <summary>
    /// Marks an idempotent operation as completed.
    /// </summary>
    /// <param name="operation">The idempotent operation.</param>
    /// <param name="completedAt">The time at which processing completed.</param>
    /// <param name="resultFingerprint">An optional stable fingerprint of the completed result.</param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns>A task that completes when the entry has been updated.</returns>
    ValueTask Complete(
        IdempotencyOperation operation,
        DateTimeOffset completedAt,
        string? resultFingerprint,
        CancellationToken ct);

    /// <summary>
    /// Marks an idempotent operation as completed without recording a result fingerprint.
    /// </summary>
    /// <param name="operation">The idempotent operation.</param>
    /// <param name="completedAt">The time at which processing completed.</param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns>A task that completes when the entry has been updated.</returns>
    async ValueTask Complete(
        IdempotencyOperation operation,
        DateTimeOffset completedAt,
        CancellationToken ct) => await Complete(
            operation,
            completedAt,
            resultFingerprint: null,
            ct: ct).ConfigureAwait(false);

    /// <summary>
    /// Stages an idempotent operation as completed for a caller-owned unit-of-work commit.
    /// </summary>
    /// <param name="operation">The idempotent operation.</param>
    /// <param name="completedAt">The time at which processing completed.</param>
    /// <param name="resultFingerprint">An optional stable fingerprint of the completed result.</param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns>A task that completes when the entry has been staged.</returns>
    ValueTask StageCompletion(
        IdempotencyOperation operation,
        DateTimeOffset completedAt,
        string? resultFingerprint,
        CancellationToken ct);

    /// <summary>
    /// Gets the stored idempotency entry for an operation, when one exists.
    /// </summary>
    /// <param name="operation">The idempotent operation.</param>
    /// <param name="ct">A token that can cancel the operation.</param>
    /// <returns>The stored entry, or <see langword="null" /> when none exists.</returns>
    ValueTask<IdempotencyEntry?> Get(IdempotencyOperation operation, CancellationToken ct);
}
