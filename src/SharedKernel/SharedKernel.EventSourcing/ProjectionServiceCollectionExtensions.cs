using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.EventSourcing;

/// <summary>
/// Registers the projection runner and its polling host.
/// </summary>
public static class ProjectionServiceCollectionExtensions
{
    /// <summary>
    /// Registers a scoped <see cref="ProjectionRunner" /> and a hosted service that polls it.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="options">The batch size, poll interval and telemetry of the bounded context.</param>
    /// <returns>The configured service collection.</returns>
    /// <remarks>
    /// The host resolves <see cref="IEventStore" />, <see cref="IProjectionCheckpointStore" /> and every
    /// <see cref="IProjection" /> from the batch scope, so register them as scoped or singleton services.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services" /> or <paramref name="options" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">Thrown when the service name of <paramref name="options" /> is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the batch size or poll interval of <paramref name="options" /> is not positive.</exception>
    public static IServiceCollection AddProjectionRunner(this IServiceCollection services, ProjectionRunnerOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        services.TryAddSingleton(options);
        services.TryAddScoped<ProjectionRunner>();
        services.AddHostedService<ProjectionHostedService>();

        return services;
    }
}
