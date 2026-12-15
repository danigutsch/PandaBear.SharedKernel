using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharedKernel.Scheduling;

namespace SharedKernel.EventSourcing;

/// <summary>
/// Polls and runs the registered projections of a <see cref="ProjectionRunner" /> in a fresh dependency-injection scope per batch.
/// </summary>
public sealed class ProjectionHostedService : PollingBackgroundService
{
    private readonly IServiceScopeFactory scopeFactory;

    /// <summary>Initializes the polling host.</summary>
    /// <param name="scopeFactory">Creates the scope each batch runs in.</param>
    /// <param name="meterFactory">Creates the scheduling meter of this host.</param>
    /// <param name="logger">Logs polling failures.</param>
    /// <param name="options">The service name, poll interval and telemetry of the host.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">Thrown when the service name of <paramref name="options" /> is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the batch size or poll interval of <paramref name="options" /> is not positive.</exception>
    public ProjectionHostedService(
        IServiceScopeFactory scopeFactory,
        IMeterFactory meterFactory,
        ILogger<ProjectionHostedService> logger,
        ProjectionRunnerOptions options)
        : base(logger, Checked(options).ServiceName, options.PollInterval, meterFactory)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);

        this.scopeFactory = scopeFactory;
    }

    /// <summary>Runs one projection batch and returns the number of events processed.</summary>
    /// <param name="stoppingToken">The token signaled when the host is shutting down.</param>
    /// <returns>The number of projected events.</returns>
    protected override async ValueTask<int> ExecuteBatch(CancellationToken stoppingToken)
    {
        using var scope = scopeFactory.CreateScope();
        var runner = scope.ServiceProvider.GetRequiredService<ProjectionRunner>();

        return await runner.Project(stoppingToken).ConfigureAwait(false);
    }

    private static ProjectionRunnerOptions Checked(ProjectionRunnerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        return options;
    }
}
