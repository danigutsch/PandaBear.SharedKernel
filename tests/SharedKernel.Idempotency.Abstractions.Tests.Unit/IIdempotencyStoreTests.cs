namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>
/// Tests how IIdempotencyStore.Complete passes its result fingerprint through to the store.
/// </summary>
public sealed class IIdempotencyStoreTests
{
    [Fact]
    public async Task Complete_with_result_fingerprint_forwards_fingerprint()
    {
        // Arrange
        var store = new RecordingIdempotencyStore();
        var operation = new IdempotencyOperation(
            IdempotencyScope.From("request:create-booking"),
            IdempotencyKey.From("request-123"));
        var completedAt = new DateTimeOffset(2026, 6, 21, 10, 0, 1, TimeSpan.Zero);
        using var cts = new CancellationTokenSource();

        // Act
        await store.Complete(operation, completedAt, "sha256:booking-response", cts.Token);

        // Assert
        store.CompletedOperation.ShouldBe(operation);
        store.CompletedAt.ShouldBe(completedAt);
        store.ResultFingerprint.ShouldBe("sha256:booking-response");
        store.CancellationToken.ShouldBe(cts.Token);
        store.CompleteCallCount.ShouldBe(1);
    }

    [Fact]
    public async Task Complete_with_null_result_fingerprint_preserves_null_fingerprint()
    {
        // Arrange
        var store = new RecordingIdempotencyStore();
        var operation = new IdempotencyOperation(
            IdempotencyScope.From("projection:catalog-tour"),
            IdempotencyKey.From("event-42"));
        var completedAt = new DateTimeOffset(2026, 6, 21, 10, 0, 2, TimeSpan.Zero);

        // Act
        await store.Complete(operation, completedAt, resultFingerprint: null, CancellationToken.None);

        // Assert
        store.CompletedOperation.ShouldBe(operation);
        store.CompletedAt.ShouldBe(completedAt);
        store.ResultFingerprint.ShouldBeNull();
        store.CancellationToken.ShouldBe(CancellationToken.None);
        store.CompleteCallCount.ShouldBe(1);
    }
}
