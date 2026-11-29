namespace SharedKernel.Idempotency;

/// <summary>
/// Describes one entry that a retention purge deleted, with the values that were stored when it was deleted.
/// </summary>
/// <remarks>
/// The scope and key are the stored strings, not parsed values, so a purge can report every row it deletes.
/// Together they identify the entry.
/// </remarks>
/// <param name="Scope">The stored scope of the entry.</param>
/// <param name="Key">The stored key of the entry, unique inside <paramref name="Scope" />.</param>
/// <param name="StartedAt">The stored time at which processing started.</param>
/// <param name="CompletedAt">The stored time at which processing completed, or <see langword="null" /> when it never completed.</param>
/// <param name="RetentionOwner">The stored retention owner key, or <see langword="null" /> when none was recorded.</param>
public sealed record IdempotencyPurgedEntry(
    string Scope,
    string Key,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? RetentionOwner);
