using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.Scheduling.Tests.Unit;

/// <summary>
/// A polling service on a controlled time provider that counts its drain cycles. Every batch finds no work; a cycle entered while
/// <see cref="Hold" /> is set waits for that task before it drains.
/// </summary>
/// <param name="meterFactory">The meter factory of the service's container.</param>
/// <param name="timeProvider">The time provider that owns the delay between cycles.</param>
internal sealed class WakePollingProbe(IMeterFactory meterFactory, TimeProvider timeProvider)
    : PollingBackgroundService(NullLogger.Instance, "wake-probe", PollInterval, meterFactory, timeProvider)
{
    private readonly TaskCompletionSource firstCycleEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int cycleCalls;

    /// <summary>Gets the delay between cycles.</summary>
    public static TimeSpan PollInterval { get; } = TimeSpan.FromHours(1);

    /// <summary>Gets the number of drain cycles entered.</summary>
    public int CycleCalls => Volatile.Read(ref cycleCalls);

    /// <summary>Gets a task that completes when the first cycle is entered.</summary>
    public Task FirstCycleEntered => firstCycleEntered.Task;

    /// <summary>Gets or sets the task that a cycle waits for before it drains.</summary>
    public Task? Hold { get; set; }

    /// <inheritdoc />
    protected override async ValueTask ExecuteDrainCycle(CancellationToken stoppingToken)
    {
        Interlocked.Increment(ref cycleCalls);
        firstCycleEntered.TrySetResult();
        if (Hold is { } hold)
        {
            await hold.WaitAsync(stoppingToken);
        }

        await base.ExecuteDrainCycle(stoppingToken);
    }

    /// <inheritdoc />
    protected override ValueTask<int> ExecuteBatch(CancellationToken stoppingToken) => ValueTask.FromResult(0);
}
