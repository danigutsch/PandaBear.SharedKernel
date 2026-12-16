namespace SharedKernel.Testing.Idempotency;

/// <summary>Names an operation of <see cref="SharedKernel.Idempotency.IIdempotencyStore" /> or <see cref="SharedKernel.Idempotency.IIdempotencyRetentionStore" /> that a test double can record or fail.</summary>
public enum IdempotencyStoreOperation
{
    /// <summary>Either <c>TryStart</c> overload.</summary>
    TryStart = 0,

    /// <summary><c>Complete</c>.</summary>
    Complete = 1,

    /// <summary><c>StageCompletion</c>.</summary>
    StageCompletion = 2,

    /// <summary><c>Get</c>.</summary>
    Get = 3,

    /// <summary>Any of the four purge methods of <see cref="SharedKernel.Idempotency.IIdempotencyRetentionStore" />.</summary>
    PurgeExpired = 4,

    /// <summary><see cref="SharedKernel.Idempotency.IIdempotencyRetentionStore.Remove" />.</summary>
    Remove = 5,
}
