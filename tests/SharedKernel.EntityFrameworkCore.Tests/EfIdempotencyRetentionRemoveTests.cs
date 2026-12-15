using SharedKernel.Idempotency.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Tests that the EF Core retention store removes the entry of one operation.
/// </summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.IdempotencyCapability)]
public sealed class EfIdempotencyRetentionRemoveTests
{
    private static readonly DateTimeOffset StartedAt = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Remove_deletes_an_existing_entry_and_reports_it()
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        var store = new EfIdempotencyStore<ConsumerIdempotencyDbContext>(dbContext);
        var retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
        var operation = IdempotencyOperationTestFactory.Create();
        await store.TryStart(operation, StartedAt, TimeSpan.FromMinutes(5), CancellationToken.None);
        await store.Complete(operation, StartedAt.AddSeconds(1), resultFingerprint: null, CancellationToken.None);

        // Act
        var removed = await retention.Remove(operation, CancellationToken.None);
        var afterwards = await store.Get(operation, CancellationToken.None);

        // Assert
        removed.ShouldBeTrue();
        afterwards.ShouldBeNull();
    }

    [Fact]
    public async Task Remove_reports_false_when_no_entry_exists()
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        var retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);

        // Act
        var removed = await retention.Remove(IdempotencyOperationTestFactory.Create(), CancellationToken.None);

        // Assert
        removed.ShouldBeFalse();
    }

    [Fact]
    public async Task Remove_lets_a_later_start_with_the_same_key_begin_a_new_operation()
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        var store = new EfIdempotencyStore<ConsumerIdempotencyDbContext>(dbContext);
        var retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
        var operation = IdempotencyOperationTestFactory.Create();
        await store.TryStart(operation, StartedAt, TimeSpan.FromMinutes(5), CancellationToken.None);
        await retention.Remove(operation, CancellationToken.None);

        // Act
        var restarted = await store.TryStart(operation, StartedAt.AddSeconds(5), TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        restarted.Started.ShouldBeTrue();
    }

    [Fact]
    public async Task Remove_only_deletes_the_entry_of_the_named_operation()
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        var store = new EfIdempotencyStore<ConsumerIdempotencyDbContext>(dbContext);
        var retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
        var removedOperation = IdempotencyOperationTestFactory.Create();
        var keptOperation = IdempotencyOperationTestFactory.Create();
        await store.TryStart(removedOperation, StartedAt, TimeSpan.FromMinutes(5), CancellationToken.None);
        await store.TryStart(keptOperation, StartedAt, TimeSpan.FromMinutes(5), CancellationToken.None);

        // Act
        await retention.Remove(removedOperation, CancellationToken.None);
        var kept = await store.Get(keptOperation, CancellationToken.None);

        // Assert
        kept.ShouldNotBeNull();
    }

    [Fact]
    public async Task Remove_honours_a_cancelled_token()
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        var retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Func<Task> remove = async () => await retention.Remove(IdempotencyOperationTestFactory.Create(), cancellation.Token);

        // Act, Assert
        await remove.ShouldThrow<OperationCanceledException>();
    }
}
