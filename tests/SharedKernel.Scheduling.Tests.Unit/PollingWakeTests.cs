using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Scheduling.Tests.Unit;

/// <summary>
/// Tests for waking a PollingBackgroundService and for its delay between cycles on a controlled time provider.
/// </summary>
public sealed class PollingWakeTests
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Waits_the_poll_interval_after_a_cycle()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var time = new WaitObservingTimeProvider();
        using var service = new WakePollingProbe(host.GetRequiredService<IMeterFactory>(), time);

        // Act
        await service.StartAsync(ct);
        var wait = await time.NextWait(ct);
        var cycles = service.CycleCalls;
        await service.StopAsync(ct);

        // Assert
        wait.ShouldBe(WakePollingProbe.PollInterval);
        cycles.ShouldBe(1, "the service is idle after its first cycle until the interval elapses");
    }

    [Fact]
    public async Task Runs_the_next_cycle_when_the_poll_interval_elapses()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var time = new WaitObservingTimeProvider();
        using var service = new WakePollingProbe(host.GetRequiredService<IMeterFactory>(), time);
        await service.StartAsync(ct);
        await time.NextWait(ct);

        // Act
        time.Advance(WakePollingProbe.PollInterval - TimeSpan.FromTicks(1));
        var beforeTheInterval = service.CycleCalls;
        time.Advance(TimeSpan.FromTicks(1));
        await time.NextWait(ct);
        var afterTheInterval = service.CycleCalls;
        await service.StopAsync(ct);

        // Assert
        beforeTheInterval.ShouldBe(1, "the timer has not fired yet");
        afterTheInterval.ShouldBe(2, "the tick runs one cycle, then the service waits again");
    }

    [Fact]
    public async Task Wake_while_idle_runs_a_cycle_without_waiting_for_the_interval()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var time = new WaitObservingTimeProvider();
        using var service = new WakePollingProbe(host.GetRequiredService<IMeterFactory>(), time);
        await service.StartAsync(ct);
        await time.NextWait(ct);

        // Act
        service.Wake();
        await time.NextWait(ct);
        var cycles = service.CycleCalls;
        await service.StopAsync(ct);

        // Assert
        cycles.ShouldBe(2, "the wake ran one cycle although the clock never moved");
    }

    [Fact]
    public async Task Wake_during_a_cycle_runs_one_more_cycle_right_after_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var time = new WaitObservingTimeProvider();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var service = new WakePollingProbe(host.GetRequiredService<IMeterFactory>(), time) { Hold = release.Task };
        await service.StartAsync(ct);
        await service.FirstCycleEntered.WaitAsync(WaitBound, ct);

        // Act
        service.Wake();
        release.SetResult();
        await time.NextWait(ct);
        var cycles = service.CycleCalls;
        await service.StopAsync(ct);

        // Assert
        cycles.ShouldBe(2, "the cycle that was running may have missed the work, so exactly one more follows before the service idles");
    }

    [Fact]
    public async Task Several_wakes_during_a_cycle_run_only_one_more_cycle()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var time = new WaitObservingTimeProvider();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var service = new WakePollingProbe(host.GetRequiredService<IMeterFactory>(), time) { Hold = release.Task };
        await service.StartAsync(ct);
        await service.FirstCycleEntered.WaitAsync(WaitBound, ct);

        // Act
        service.Wake();
        service.Wake();
        service.Wake();
        release.SetResult();
        await time.NextWait(ct);
        var cycles = service.CycleCalls;
        await service.StopAsync(ct);

        // Assert
        cycles.ShouldBe(2, "three wakes during one cycle collapse into one following cycle");
    }

    [Fact]
    public async Task Waits_a_full_poll_interval_after_a_woken_cycle()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var time = new WaitObservingTimeProvider();
        using var service = new WakePollingProbe(host.GetRequiredService<IMeterFactory>(), time);
        await service.StartAsync(ct);
        await time.NextWait(ct);
        time.Advance(WakePollingProbe.PollInterval / 2);
        service.Wake();

        // Act
        var wait = await time.NextWait(ct);
        await service.StopAsync(ct);

        // Assert
        wait.ShouldBe(WakePollingProbe.PollInterval, "the wait after a woken cycle is a full interval, not the rest of the old one");
    }

    [Fact]
    public async Task Stops_cleanly_while_waiting_and_ignores_a_later_wake()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var time = new WaitObservingTimeProvider();
        using var service = new WakePollingProbe(host.GetRequiredService<IMeterFactory>(), time);
        await service.StartAsync(ct);
        await time.NextWait(ct);

        // Act
        await service.StopAsync(ct).WaitAsync(WaitBound, ct);
        service.Wake();
        time.Advance(WakePollingProbe.PollInterval);
        var cycles = service.CycleCalls;

        // Assert
        var executeTask = service.ExecuteTask.ShouldNotBeNull();
        executeTask.IsCanceled.ShouldBeTrue("the wait ends with the host's cancellation, not with a failure");
        cycles.ShouldBe(1, "a stopped service runs no cycle for a wake or a tick");
    }

    [Fact]
    public async Task Rejects_a_missing_time_provider()
    {
        // Arrange
        await using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var meterFactory = host.GetRequiredService<IMeterFactory>();
        Action create = () => _ = new WakePollingProbe(meterFactory, null!);

        // Act
        var exception = create.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("timeProvider");
    }
}
