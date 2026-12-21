using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>A health check that counts its runs and answers what a test tells it to.</summary>
internal sealed class CountingHealthCheck : IHealthCheck
{
    private int _runs;

    /// <summary>Gets the number of times the check ran.</summary>
    public int Runs => Volatile.Read(ref _runs);

    /// <summary>Gets or sets the status the check reports.</summary>
    public HealthStatus Status { get; set; } = HealthStatus.Healthy;

    /// <summary>Gets or sets a task the check waits for before it answers; <see langword="null"/> answers at once.</summary>
    public Task? Release { get; set; }

    /// <summary>Gets or sets a value indicating whether the check throws instead of answering.</summary>
    public bool Throws { get; set; }

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _runs);
        if (Release is { } release)
        {
            await release.WaitAsync(cancellationToken);
        }

        return Throws
            ? throw new InvalidOperationException("The dependency did not answer.")
            : new HealthCheckResult(Status);
    }
}
