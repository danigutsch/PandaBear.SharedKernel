using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SharedKernel.ServiceDefaults;

/// <summary>
/// Answers the health checks of one endpoint from the last report while it is younger than a duration, and runs them at most once at
/// a time, so the rate of probes does not decide how often the checks run.
/// </summary>
/// <param name="inner">The service that runs the checks.</param>
/// <param name="duration">How long a report answers later requests.</param>
/// <param name="time">The clock.</param>
internal sealed class CachedHealthCheckService(HealthCheckService inner, TimeSpan duration, TimeProvider time) : HealthCheckService
{
    private readonly Lock _gate = new();
    private Task<(HealthReport Report, long Completed)>? _run;

    /// <inheritdoc />
    public override async Task<HealthReport> CheckHealthAsync(
        Func<HealthCheckRegistration, bool>? predicate,
        CancellationToken cancellationToken = default)
    {
        Task<(HealthReport Report, long Completed)> run;
        lock (_gate)
        {
            if (_run is null || !IsUsable(_run))
            {
                // WHY: The run is shared, so no single request's cancellation may end it.
                _run = Run(predicate);
            }

            run = _run;
        }

        var (report, _) = await run.WaitAsync(cancellationToken).ConfigureAwait(false);
        return report;
    }

    private bool IsUsable(Task<(HealthReport Report, long Completed)> run) =>
        !run.IsCompleted || (run.IsCompletedSuccessfully && time.GetElapsedTime(run.Result.Completed) < duration);

    private async Task<(HealthReport Report, long Completed)> Run(Func<HealthCheckRegistration, bool>? predicate)
    {
        var report = await inner.CheckHealthAsync(predicate, CancellationToken.None).ConfigureAwait(false);
        return (report, time.GetTimestamp());
    }
}
