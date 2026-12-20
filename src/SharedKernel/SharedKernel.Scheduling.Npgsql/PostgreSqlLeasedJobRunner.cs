using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using SharedKernel.Npgsql;

namespace SharedKernel.Scheduling.Npgsql;

/// <summary>
/// Runs durable PostgreSQL jobs: it registers them, then acquires, renews and completes leased executions across hosts. A lost lease
/// cancels the batch in progress, and an unfinished execution is delivered again after the lease expires.
/// </summary>
/// <remarks>The handler must be repeatable for one run id: an execution can be delivered again after a lease expiry.</remarks>
public sealed class PostgreSqlLeasedJobRunner : BackgroundService
{
    private readonly PostgreSqlJobScheduler scheduler;
    private readonly IServiceScopeFactory scopeFactory;
    private readonly TimeProvider timeProvider;
    private readonly IMeterFactory meterFactory;
    private readonly PostgreSqlLeasedJobOptions options;
    private readonly LeasedJobLog log;

    /// <summary>Creates a runner.</summary>
    /// <param name="scheduler">The scheduler of the application-owned schema.</param>
    /// <param name="scopeFactory">Creates the scope of each execution, which resolves <see cref="ILeasedJobBatch"/>.</param>
    /// <param name="timeProvider">The time source of the delays and renewals.</param>
    /// <param name="meterFactory">The host's meter factory for the batch drains.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="options">The settings; <see cref="PostgreSqlLeasedJobOptions.LogEvents"/> is required.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are incomplete or out of range.</exception>
    public PostgreSqlLeasedJobRunner(
        PostgreSqlJobScheduler scheduler,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        IMeterFactory meterFactory,
        ILogger<PostgreSqlLeasedJobRunner> logger,
        PostgreSqlLeasedJobOptions options)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(meterFactory);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        this.scheduler = scheduler;
        this.scopeFactory = scopeFactory;
        this.timeProvider = timeProvider;
        this.meterFactory = meterFactory;
        this.options = options;
        log = new LeasedJobLog(logger, options.LogEvents!);
    }

    /// <summary>Registers the jobs in the scheduler tables that the host's migrations create.</summary>
    /// <param name="cancellationToken">Cancelled when startup is abandoned.</param>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        var firstDueAt = timeProvider.GetUtcNow();
        foreach (var (job, fixedDelay) in options.Jobs)
        {
            _ = await scheduler.Register(job, firstDueAt, fixedDelay, cancellationToken).ConfigureAwait(false);
        }

        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs the slots; the first slot to end stops the others. PostgreSQL coordinates the slots across hosts.</summary>
    /// <param name="stoppingToken">Cancelled when the host stops.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var slotsCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var slots = Enumerable.Range(0, options.Slots > 0 ? options.Slots : options.Jobs.Count)
            .Select(_ => RunSlot(slotsCancellation.Token))
            .ToArray();

        _ = await Task.WhenAny(slots).ConfigureAwait(false);
        await slotsCancellation.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(slots).ConfigureAwait(false);
    }

    private async Task RunSlot(CancellationToken ct)
    {
        var drains = options.Jobs.Keys.ToDictionary(
            static job => job, job => new BatchDrain(job, meterFactory), StringComparer.Ordinal);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var lease = await scheduler.Acquire(options.LeaseDuration, ct).ConfigureAwait(false);
                    if (lease is not null)
                    {
                        await RunLease(lease, drains, ct).ConfigureAwait(false);
                        continue;
                    }
                }
                catch (NpgsqlException exception) when (exception.IsTransient)
                {
                    log.SchedulerUnavailable(exception.GetType().Name);
                }

                await Task.Delay(options.IdlePollDelay, timeProvider, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            foreach (var drain in drains.Values)
            {
                drain.Dispose();
            }
        }
    }

    private async Task RunLease(PostgreSqlJobLease lease, Dictionary<string, BatchDrain> drains, CancellationToken ct)
    {
        if (!drains.TryGetValue(lease.JobName, out var drain))
        {
            log.UnknownJob(lease.RunId);
            await Complete(lease, PostgreSqlScheduleRunStatus.TerminalFailure, ct).ConfigureAwait(false);
            return;
        }

        using var drainCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var heartbeatCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var heartbeat = RenewUntilFinished(lease, drainCancellation.CancelAsync, heartbeatCancellation.Token);
        var outcome = PostgreSqlScheduleRunStatus.Succeeded;
        try
        {
            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var batch = scope.ServiceProvider.GetRequiredService<ILeasedJobBatch>();
                await drain.Run(async token => await batch.Run(lease.JobName, token).ConfigureAwait(false), drainCancellation.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (drainCancellation.IsCancellationRequested)
        {
            // The current execution stays recoverable after its lease expires.
        }
        catch (Exception exception) when (FailureFilter.CanReport(exception))
        {
            outcome = PostgreSqlScheduleRunStatus.Failed;
            log.JobFailed(lease.JobName, lease.RunId, exception.GetType().FullName ?? exception.GetType().Name);
        }
        finally
        {
            await heartbeatCancellation.CancelAsync().ConfigureAwait(false);
            await heartbeat.ConfigureAwait(false);
        }

        if (!drainCancellation.IsCancellationRequested)
        {
            await Complete(lease, outcome, ct).ConfigureAwait(false);
        }
    }

    private async Task RenewUntilFinished(PostgreSqlJobLease lease, Func<Task> cancelDrain, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(options.RenewalInterval, timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (!await scheduler.Renew(lease, options.LeaseDuration, ct).ConfigureAwait(false))
                {
                    log.LeaseLost(lease.RunId);
                    await cancelDrain().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The drain finished or the host is stopping, so renewing the lease is no longer needed.
        }
        catch (Exception exception) when (FailureFilter.CanReport(exception))
        {
            log.SchedulerUnavailable(exception.GetType().Name);
            await cancelDrain().ConfigureAwait(false);
        }
    }

    private async Task Complete(PostgreSqlJobLease lease, PostgreSqlScheduleRunStatus outcome, CancellationToken ct)
    {
        if (!await scheduler.Complete(lease, outcome, nextDueAt: null, ct).ConfigureAwait(false))
        {
            log.LeaseLost(lease.RunId);
        }
    }
}
