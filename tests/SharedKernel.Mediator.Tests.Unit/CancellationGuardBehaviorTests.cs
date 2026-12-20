namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>Tests that the cancellation guard stops a request whose caller already cancelled, before any later behavior or handler runs.</summary>
public sealed class CancellationGuardBehaviorTests
{
    [Fact]
    public async Task A_cancelled_request_throws_without_running_the_rest_of_the_pipeline()
    {
        // Arrange
        var behavior = new CancellationGuardBehavior<ActivityTestQuery, int>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var called = false;

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<OperationCanceledException>((Func<Task>)(async () =>
            await behavior.Handle(
                new ActivityTestQuery(1),
                () =>
                {
                    called = true;
                    return ValueTask.FromResult(2);
                },
                cancellation.Token).AsTask()));

        // Assert
        called.ShouldBeFalse();
        exception.CancellationToken.ShouldBe(cancellation.Token);
    }

    [Fact]
    public async Task A_live_request_runs_the_rest_of_the_pipeline()
    {
        // Arrange
        var behavior = new CancellationGuardBehavior<ActivityTestQuery, int>();

        // Act
        var response = await behavior.Handle(new ActivityTestQuery(1), static () => ValueTask.FromResult(2), CancellationToken.None);

        // Assert
        response.ShouldBe(2);
    }

    [Fact]
    public async Task A_null_request_or_continuation_is_rejected()
    {
        // Arrange
        var behavior = new CancellationGuardBehavior<ActivityTestQuery, int>();

        // Act
        var missingRequest = await ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<Task>)(async () =>
            await behavior.Handle(null!, static () => ValueTask.FromResult(2), CancellationToken.None).AsTask()));
        var missingNext = await ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<Task>)(async () =>
            await behavior.Handle(new ActivityTestQuery(1), null!, CancellationToken.None).AsTask()));

        // Assert
        missingRequest.ParamName.ShouldBe("request");
        missingNext.ParamName.ShouldBe("next");
    }
}
