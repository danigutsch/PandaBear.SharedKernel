using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.ServiceDefaults;

/// <summary>A readiness check that is unhealthy from the moment the host signals that the application is stopping.</summary>
/// <param name="lifetime">The lifetime of the host.</param>
internal sealed class StoppingHealthCheck(IHostApplicationLifetime lifetime) : IHealthCheck
{
    private static readonly Task<HealthCheckResult> Running = Task.FromResult(HealthCheckResult.Healthy());
    private static readonly Task<HealthCheckResult> Stopping = Task.FromResult(HealthCheckResult.Unhealthy("The application is stopping."));

    private readonly CancellationToken _stopping = lifetime.ApplicationStopping;

    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        _stopping.IsCancellationRequested ? Stopping : Running;
}
