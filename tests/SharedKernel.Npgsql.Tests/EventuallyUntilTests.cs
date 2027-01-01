using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests Eventually.Until, which polls a probe until it returns a value (a row another process writes, a message that arrives).</summary>
public sealed class EventuallyUntilTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(5);

    [Fact]
    public async Task The_first_value_the_probe_returns_is_returned_without_waiting_for_the_timeout()
    {
        // Arrange
        var attempts = 0;

        // Act
        var value = await Eventually.Until(_ =>
        {
            attempts++;
            return Task.FromResult(attempts < 3 ? null : "found");
        }, TimeSpan.FromSeconds(30), Interval, TestContext.Current.CancellationToken);

        // Assert
        value.ShouldBe("found");
        attempts.ShouldBe(3, "the probe must run until it returns a value and then stop");
    }

    [Fact]
    public async Task A_probe_that_never_returns_a_value_times_out_with_the_attempt_count()
    {
        // Act
        var timeout = await ShouldAssertionExtensions.ShouldThrow<TimeoutException>(async () => await Eventually.Until(_ => Task.FromResult<string?>(null), TimeSpan.FromMilliseconds(100), Interval, TestContext.Current.CancellationToken));

        // Assert
        timeout.Message.ShouldContain("attempts", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_probe_that_hangs_is_cancelled_at_the_deadline_and_reported_as_a_timeout()
    {
        // Act
        var timeout = await ShouldAssertionExtensions.ShouldThrow<TimeoutException>(async () => await Eventually.Until<string>(
            async ct =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return null;
            },
            TimeSpan.FromMilliseconds(100),
            Interval,
            TestContext.Current.CancellationToken));

        // Assert
        timeout.InnerException.ShouldBeNull("the deadline is the timeout, not a failure of the probe");
    }

    [Fact]
    public async Task A_probe_that_fails_stops_the_wait_with_its_exception()
    {
        // Arrange
        var attempts = 0;

        // Act
        var failure = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await Eventually.Until<string>(_ =>
        {
            attempts++;
            throw new InvalidOperationException("broken probe");
        }, TimeSpan.FromSeconds(30), Interval, TestContext.Current.CancellationToken));

        // Assert
        failure.Message.ShouldBe("broken probe");
        attempts.ShouldBe(1, "a broken probe is a bug, not a state that is not reached yet");
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_reported_as_a_timeout()
    {
        // Arrange
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await caller.CancelAsync();

        // Act
        var cancelled = await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>(async () => await Eventually.Until(_ => Task.FromResult<string?>("found"), TimeSpan.FromSeconds(30), caller.Token));

        // Assert
        cancelled.CancellationToken.ShouldBe(caller.Token);
    }

    [Fact]
    public async Task A_non_positive_timeout_or_interval_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> zeroTimeout = async () => await Eventually.Until(_ => Task.FromResult<string?>("found"), TimeSpan.Zero, ct);
        Func<Task> zeroInterval = async () => await Eventually.Until(_ => Task.FromResult<string?>("found"), TimeSpan.FromSeconds(1), TimeSpan.Zero, ct);

        // Act
        var timeout = await zeroTimeout.ShouldThrow<ArgumentOutOfRangeException>();
        var interval = await zeroInterval.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        timeout.ParamName.ShouldBe("timeout");
        interval.ParamName.ShouldBe("interval");
    }
}
