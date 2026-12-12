using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace SharedKernel.Scheduling.Tests.Unit;

/// <summary>
/// A polling service that reports on the scheduling meter of a meter factory. With <c>block</c> its first batch waits until it is
/// stopped; otherwise every batch finds no work.
/// </summary>
/// <param name="logger">The logger.</param>
/// <param name="serviceName">The service name.</param>
/// <param name="meterFactory">The meter factory of the service's container.</param>
/// <param name="block">Whether the first batch waits until the service stops.</param>
internal sealed class BlockingPollingService(ILogger logger, string serviceName, IMeterFactory meterFactory, bool block)
    : PollingBackgroundService(logger, serviceName, TimeSpan.FromHours(1), meterFactory)
{
    private readonly TaskCompletionSource batchStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the first batch starts.</summary>
    public Task BatchStarted => batchStarted.Task;

    /// <inheritdoc />
    protected override async ValueTask<int> ExecuteBatch(CancellationToken stoppingToken)
    {
        batchStarted.TrySetResult();
        if (block)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }

        return 0;
    }
}
