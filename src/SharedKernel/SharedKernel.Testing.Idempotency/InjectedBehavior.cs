namespace SharedKernel.Testing.Idempotency;

/// <summary>A failure or cancellation that a store call throws when its operation matches.</summary>
/// <param name="Operation">The operation that triggers it.</param>
/// <param name="Exception">The exception to throw, or <see langword="null"/> to throw <see cref="OperationCanceledException"/>.</param>
/// <param name="Once">Whether the behavior is removed after it triggers.</param>
internal sealed record InjectedBehavior(IdempotencyStoreOperation Operation, Exception? Exception, bool Once);
