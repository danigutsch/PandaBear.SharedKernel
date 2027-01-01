namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Tests that the EF Core retention store removes the entry of one operation.
/// </summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.IdempotencyCapability)]
public sealed class EfIdempotencyRetentionRemoveTests
{
    private static readonly DateTimeOffset StartedAt = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Remove_deletes_an_existing_entry_and_reports_it()
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();
        await scenario.Store.TryStart(scenario.Operation, StartedAt, TimeSpan.FromMinutes(5), CancellationToken.None);
        await scenario.Store.Complete(scenario.Operation, StartedAt.AddSeconds(1), resultFingerprint: null, CancellationToken.None);

        // Act
        var removed = await scenario.Retention.Remove(scenario.Operation, CancellationToken.None);
        var afterwards = await scenario.Store.Get(scenario.Operation, CancellationToken.None);

        // Assert
        removed.ShouldBeTrue();
        afterwards.ShouldBeNull();
    }

    [Fact]
    public async Task Remove_reports_false_when_no_entry_exists()
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();

        // Act
        var removed = await scenario.Retention.Remove(IdempotencyOperationTestFactory.Create(), CancellationToken.None);

        // Assert
        removed.ShouldBeFalse();
    }

    [Fact]
    public async Task Remove_lets_a_later_start_with_the_same_key_begin_a_new_operation()
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();
        await scenario.Store.TryStart(scenario.Operation, StartedAt, TimeSpan.FromMinutes(5), CancellationToken.None);
        await scenario.Retention.Remove(scenario.Operation, CancellationToken.None);

        // Act
        var restarted = await scenario.Store.TryStart(scenario.Operation, StartedAt.AddSeconds(5), TimeSpan.FromMinutes(5), CancellationToken.None);

        // Assert
        restarted.Started.ShouldBeTrue();
    }

    [Fact]
    public async Task Remove_only_deletes_the_entry_of_the_named_operation()
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();
        var removedOperation = IdempotencyOperationTestFactory.Create();
        var keptOperation = IdempotencyOperationTestFactory.Create();
        await scenario.Store.TryStart(removedOperation, StartedAt, TimeSpan.FromMinutes(5), CancellationToken.None);
        await scenario.Store.TryStart(keptOperation, StartedAt, TimeSpan.FromMinutes(5), CancellationToken.None);

        // Act
        await scenario.Retention.Remove(removedOperation, CancellationToken.None);
        var kept = await scenario.Store.Get(keptOperation, CancellationToken.None);

        // Assert
        kept.ShouldNotBeNull();
    }

    [Fact]
    public async Task Remove_honours_a_cancelled_token()
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act, Assert
        await ShouldAssertionExtensions.ShouldThrow<OperationCanceledException>(async () => await scenario.Retention.Remove(IdempotencyOperationTestFactory.Create(), cancellation.Token));
    }
}
