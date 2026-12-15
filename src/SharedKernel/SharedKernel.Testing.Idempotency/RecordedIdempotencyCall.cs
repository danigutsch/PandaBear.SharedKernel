using SharedKernel.Idempotency;

namespace SharedKernel.Testing.Idempotency;

/// <summary>One call that reached an <see cref="InMemoryIdempotencyStore" />, with the arguments the caller passed.</summary>
/// <param name="Kind">The store operation that was called.</param>
/// <param name="Operation">The idempotent operation the call named, or <see langword="null" /> for a purge, which covers many operations.</param>
/// <param name="At">The start time of a start, the completion time of a completion, the cutoff of a purge, or <see langword="null" /> for a read.</param>
/// <param name="LockDuration">The lock duration of a start, or <see langword="null" />.</param>
/// <param name="RetentionOwner">The retention owner of a start that passed one, or <see langword="null" />.</param>
/// <param name="ResultFingerprint">The result fingerprint of a completion, or <see langword="null" />.</param>
/// <param name="CancellationToken">The token the caller passed.</param>
public sealed record RecordedIdempotencyCall(
    IdempotencyStoreOperation Kind,
    IdempotencyOperation? Operation,
    DateTimeOffset? At,
    TimeSpan? LockDuration,
    string? RetentionOwner,
    string? ResultFingerprint,
    CancellationToken CancellationToken);
