using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.Scheduling.Tests;

/// <summary>
/// Tests that drains and polling services report on the scheduling meter of their container's meter factory: two hosts in one process,
/// with a drain of the same name each, keep their active-batch readings apart, as each host's own metric reader sees them.
/// </summary>
public sealed class SchedulingMeterFactoryTests
{
    private const string ServiceName = "shared-worker";
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Two_containers_keep_the_batch_age_of_their_drains_apart()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var busyHost = new ServiceCollection().AddMetrics().BuildServiceProvider();
        await using var idleHost = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var busyFactory = busyHost.GetRequiredService<IMeterFactory>();
        var idleFactory = idleHost.GetRequiredService<IMeterFactory>();
        using var busyReader = new ScopedGaugeReader(busyFactory, SchedulingTelemetry.Name, SchedulingTelemetry.MetricPollingBatchActiveDuration);
        using var idleReader = new ScopedGaugeReader(idleFactory, SchedulingTelemetry.Name, SchedulingTelemetry.MetricPollingBatchActiveDuration);
        using var busy = new BatchDrain(ServiceName, busyFactory);
        using var idle = new BatchDrain(ServiceName, idleFactory);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = busy.Run(
            token =>
            {
                if (started.TrySetResult())
                {
                    return new ValueTask<int>(release.Task.WaitAsync(token));
                }

                return ValueTask.FromResult(0);
            },
            ct).AsTask();
        await started.Task.WaitAsync(WaitBound, ct);

        // Act
        var busyReadings = busyReader.Read();
        var idleReadings = idleReader.Read();
        release.SetResult(0);
        await run.WaitAsync(WaitBound, ct);

        // Assert
        var busyReading = busyReadings.ShouldHaveSingleItem("the busy host's reader sees its own drain only");
        busyReading.Value.ShouldBeGreaterThan(0, "the busy host's batch is running");
        busyReading.Tags.GetValueOrDefault(SchedulingTelemetry.TagServiceName).ShouldBe(ServiceName);
        var idleReading = idleReadings.ShouldHaveSingleItem("the idle host's reader sees its own drain only");
        idleReading.Value.ShouldBe(0, "the idle host has no running batch, whatever another host in the process runs");
        idleReading.Tags.GetValueOrDefault(SchedulingTelemetry.TagServiceName).ShouldBe(ServiceName);
    }

    [Fact]
    public async Task Two_containers_keep_the_batch_age_of_their_polling_services_apart()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var busyHost = new ServiceCollection().AddMetrics().BuildServiceProvider();
        await using var idleHost = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var busyFactory = busyHost.GetRequiredService<IMeterFactory>();
        var idleFactory = idleHost.GetRequiredService<IMeterFactory>();
        using var busyReader = new ScopedGaugeReader(busyFactory, SchedulingTelemetry.Name, SchedulingTelemetry.MetricPollingBatchActiveDuration);
        using var idleReader = new ScopedGaugeReader(idleFactory, SchedulingTelemetry.Name, SchedulingTelemetry.MetricPollingBatchActiveDuration);
        using var busy = new BlockingPollingService(NullLogger.Instance, ServiceName, busyFactory, block: true);
        using var idle = new BlockingPollingService(NullLogger.Instance, ServiceName, idleFactory, block: false);
        await busy.StartAsync(ct);
        await idle.StartAsync(ct);
        await busy.BatchStarted.WaitAsync(WaitBound, ct);
        await idle.BatchStarted.WaitAsync(WaitBound, ct);

        // Act
        var busyReadings = busyReader.Read();
        var idleReadings = idleReader.Read();
        await busy.StopAsync(ct);
        await idle.StopAsync(ct);

        // Assert
        busyReadings.ShouldHaveSingleItem("the busy host's reader sees its own polling service only")
            .Value.ShouldBeGreaterThan(0, "the busy host's batch is running");
        idleReadings.ShouldHaveSingleItem("the idle host's reader sees its own polling service only")
            .Value.ShouldBe(0, "the idle host waits for its next poll, whatever another host in the process runs");
    }

    [Fact]
    public void A_drain_needs_a_meter_factory_when_it_is_given_one()
    {
        // Arrange
        Action create = () => _ = new BatchDrain(ServiceName, null!);

        // Act
        var refused = create.ShouldThrow<ArgumentNullException>();

        // Assert
        refused.ParamName.ShouldBe("meterFactory");
    }

    [Fact]
    public void A_polling_service_needs_a_meter_factory_when_it_is_given_one()
    {
        // Arrange
        Action create = () => _ = new BlockingPollingService(NullLogger.Instance, ServiceName, null!, block: false);

        // Act
        var refused = create.ShouldThrow<ArgumentNullException>();

        // Assert
        refused.ParamName.ShouldBe("meterFactory");
    }

    [Fact]
    public void A_polling_service_checks_its_name_before_it_creates_a_meter()
    {
        // Arrange
        using var host = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var meterFactory = host.GetRequiredService<IMeterFactory>();
        Action create = () => _ = new BlockingPollingService(NullLogger.Instance, " ", meterFactory, block: false);

        // Act
        var refused = create.ShouldThrow<ArgumentException>();

        // Assert
        refused.ParamName.ShouldBe("serviceName");
    }
}
