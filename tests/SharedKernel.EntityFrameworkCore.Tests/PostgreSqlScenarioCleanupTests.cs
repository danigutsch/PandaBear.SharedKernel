namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Tests PostgreSqlScenarioCleanup.
/// </summary>
[Trait(TestTraitNames.ScopeName, "integration")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.IdempotencyCapability)]
public sealed class PostgreSqlScenarioCleanupTests
{
    [Fact]
    public async Task Setup_failure_cleanup_attempts_every_resource_and_preserves_failures()
    {
        // Arrange
        var operationFailure = new InvalidOperationException("setup failed");
        var cleanupFailure = new IOException("cleanup failed");
        var disposalOrder = new List<string>();
        await using var failingResource = new TrackingAsyncDisposable("first", disposalOrder, cleanupFailure);
        await using var succeedingResource = new TrackingAsyncDisposable("second", disposalOrder);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<AggregateException>(async () => await PostgreSqlScenarioCleanup.DisposeResources(
            operationFailure,
            failingResource,
            succeedingResource));

        // Assert
        failingResource.DisposeCalled.ShouldBeTrue();
        succeedingResource.DisposeCalled.ShouldBeTrue();
        disposalOrder.ShouldBe(["first", "second"]);
        exception.InnerExceptions.Count.ShouldBe(2);
        exception.InnerExceptions[0].ShouldBeSameAs(operationFailure);
        exception.InnerExceptions[1].ShouldBeSameAs(cleanupFailure);
    }
}
