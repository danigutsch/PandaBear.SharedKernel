using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SharedKernel.Scheduling;

/// <summary>
/// Runs batches of background work until the queue is drained, then waits before polling again.
/// </summary>
/// <remarks>
/// This base class is intended for lightweight, host-owned polling loops. It is not a durable
/// scheduler, queue, or job store by itself; implementations remain responsible for persistence,
/// locking, idempotency, and business-specific retry state.
/// </remarks>
public abstract partial class PollingBackgroundService : BackgroundService
{
    private readonly ILogger logger;
    private readonly string serviceName;
    private readonly TimeSpan pollInterval;
    private readonly SchedulingInstruments instruments;
    private readonly BatchDrainExecution drain;
    private readonly Func<CancellationToken, ValueTask<int>> batch;
    private readonly TimeProvider timeProvider;
    private TaskCompletionSource wake = NewSignal();

    /// <summary>
    /// Initializes a new instance of the <see cref="PollingBackgroundService" /> class that reports on the process-wide scheduling meter,
    /// where every polling service of the process with the same name shares the active-batch gauge series. A host prefers
    /// <see cref="PollingBackgroundService(ILogger, string, TimeSpan, IMeterFactory)" />.
    /// </summary>
    /// <param name="logger">The logger used for polling failures.</param>
    /// <param name="serviceName">The stable, low-cardinality name used for the polling service's telemetry.</param>
    /// <param name="pollInterval">The delay after all currently available work has been drained.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="logger" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="serviceName" /> is blank.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="pollInterval" /> is less than or equal to <see cref="TimeSpan.Zero" />.
    /// </exception>
    protected PollingBackgroundService(ILogger logger, string serviceName, TimeSpan pollInterval)
        : this(logger, Checked(logger, serviceName, pollInterval), pollInterval, SchedulingInstruments.Shared, TimeProvider.System)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PollingBackgroundService" /> class that reports on the scheduling meter of the host's
    /// meter factory, so only the polling services and drains of the same dependency-injection container share a gauge series.
    /// </summary>
    /// <param name="logger">The logger used for polling failures.</param>
    /// <param name="serviceName">The stable, low-cardinality name used for the polling service's telemetry.</param>
    /// <param name="pollInterval">The delay after all currently available work has been drained.</param>
    /// <param name="meterFactory">The meter factory of the host's dependency-injection container; it owns the scheduling meter.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="logger" /> or <paramref name="meterFactory" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="serviceName" /> is blank.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="pollInterval" /> is less than or equal to <see cref="TimeSpan.Zero" />.
    /// </exception>
    protected PollingBackgroundService(ILogger logger, string serviceName, TimeSpan pollInterval, IMeterFactory meterFactory)
        : this(
            logger,
            Checked(logger, serviceName, pollInterval),
            pollInterval,
            SchedulingInstruments.For(meterFactory ?? throw new ArgumentNullException(nameof(meterFactory))),
            TimeProvider.System)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PollingBackgroundService" /> class that reports on the scheduling meter of the host's
    /// meter factory and measures the delay between cycles with the host's time provider, so a test controls when the next poll is due.
    /// </summary>
    /// <param name="logger">The logger used for polling failures.</param>
    /// <param name="serviceName">The stable, low-cardinality name used for the polling service's telemetry.</param>
    /// <param name="pollInterval">The delay after all currently available work has been drained.</param>
    /// <param name="meterFactory">The meter factory of the host's dependency-injection container; it owns the scheduling meter.</param>
    /// <param name="timeProvider">The time provider that creates the timer for the delay between cycles.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="logger" />, <paramref name="meterFactory" /> or <paramref name="timeProvider" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="serviceName" /> is blank.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="pollInterval" /> is less than or equal to <see cref="TimeSpan.Zero" />.
    /// </exception>
    protected PollingBackgroundService(
        ILogger logger,
        string serviceName,
        TimeSpan pollInterval,
        IMeterFactory meterFactory,
        TimeProvider timeProvider)
        : this(
            logger,
            Checked(logger, serviceName, pollInterval),
            pollInterval,
            SchedulingInstruments.For(meterFactory ?? throw new ArgumentNullException(nameof(meterFactory))),
            timeProvider ?? throw new ArgumentNullException(nameof(timeProvider)))
    {
    }

    private PollingBackgroundService(
        ILogger logger,
        string serviceName,
        TimeSpan pollInterval,
        SchedulingInstruments instruments,
        TimeProvider timeProvider)
    {
        this.timeProvider = timeProvider;
        this.logger = logger;
        this.serviceName = serviceName;
        this.pollInterval = pollInterval;
        this.instruments = instruments;
        drain = new BatchDrainExecution(serviceName, instruments);
        batch = ExecuteBatch;
    }

    /// <summary>
    /// Makes the service run a drain cycle now instead of waiting for the rest of the poll interval.
    /// </summary>
    /// <remarks>
    /// A caller that learns of new work, such as a change notification, calls this after the work is visible to a batch. A wake
    /// during a running cycle schedules exactly one more cycle right after it, because that cycle may have looked before the work
    /// arrived. Several wakes before that next cycle starts count as one. The method is thread-safe, never blocks, and does nothing
    /// for a service that is not running. Polling at the interval continues either way, so a lost wake only delays work.
    /// </remarks>
    public void Wake() => Volatile.Read(ref wake).TrySetResult();

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        drain.StartObserving(stoppingToken);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                // WHY: The signal is replaced before the cycle starts, so a wake that arrives while the cycle runs ends the next wait.
                var signal = NewSignal();
                Volatile.Write(ref wake, signal);
                try
                {
                    await ExecuteDrainCycle(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception) when (ShouldContinueAfterFailure(exception))
                {
                    var errorType = exception.GetType();
                    instruments.PollingFailures.Add(
                        1,
                        new KeyValuePair<string, object?>(SchedulingTelemetry.TagServiceName, serviceName),
                        new KeyValuePair<string, object?>(SchedulingTelemetry.TagErrorType, errorType.FullName));
                    LogPollingFailure(logger, serviceName, errorType.FullName ?? errorType.Name);
                }

                await WaitForTickOrWake(signal, stoppingToken).ConfigureAwait(false);
            }
        }
        finally
        {
            drain.StopObserving();
        }
    }

    /// <summary>Runs one complete drain cycle, including its final empty batch.</summary>
    /// <remarks>
    /// Overrides can observe the cycle's start and outcome by awaiting this implementation once.
    /// The polling loop handles exceptions from the override and applies the configured delay when polling continues.
    /// </remarks>
    /// <param name="stoppingToken">The token signaled when the host is shutting down.</param>
    protected virtual async ValueTask ExecuteDrainCycle(CancellationToken stoppingToken) => await drain.Run(batch, stoppingToken).ConfigureAwait(false);

    /// <summary>
    /// Processes one batch of currently available work.
    /// </summary>
    /// <param name="stoppingToken">The token signaled when the host is shutting down.</param>
    /// <returns>The number of work items processed by the batch.</returns>
    protected abstract ValueTask<int> ExecuteBatch(CancellationToken stoppingToken);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task WaitForTickOrWake(TaskCompletionSource signal, CancellationToken stoppingToken)
    {
        if (signal.Task.IsCompleted)
        {
            return;
        }

        var timer = timeProvider.CreateTimer(
            static state => ((TaskCompletionSource)state!).TrySetResult(),
            signal,
            pollInterval,
            Timeout.InfiniteTimeSpan);
        await using (timer.ConfigureAwait(false))
        {
            await signal.Task.WaitAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private static string Checked(ILogger logger, string serviceName, TimeSpan pollInterval)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        if (pollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval), pollInterval, "Poll interval must be greater than zero.");
        }

        return serviceName;
    }

    private static bool ShouldContinueAfterFailure(Exception exception)
    {
        return FailureFilter.CanReport(exception);
    }

    [LoggerMessage(3001, LogLevel.Error, "Polling service {ServiceName} failed while processing background work. Error type: {ErrorType}.", EventName = "PollingCycleFailed")]
    private static partial void LogPollingFailure(ILogger logger, string serviceName, string errorType);
}
