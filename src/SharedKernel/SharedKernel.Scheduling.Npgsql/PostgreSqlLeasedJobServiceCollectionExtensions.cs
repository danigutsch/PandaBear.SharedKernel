using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharedKernel.Npgsql;

namespace SharedKernel.Scheduling.Npgsql;

/// <summary>Registers <see cref="PostgreSqlLeasedJobRunner"/>.</summary>
public static class PostgreSqlLeasedJobServiceCollectionExtensions
{
    /// <summary>Registers the runner as a hosted service and <typeparamref name="TBatch"/> as the scoped batch handler of every job.</summary>
    /// <typeparam name="TBatch">The batch handler, resolved from a new scope for each leased execution.</typeparam>
    /// <param name="services">The service collection; it must already hold a <see cref="PostgreSqlJobScheduler"/>.</param>
    /// <param name="configure">Declares the jobs, timings and log event ids.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are incomplete or out of range.</exception>
    /// <exception cref="InvalidOperationException">The runner is already registered.</exception>
    public static IServiceCollection AddPostgreSqlLeasedJobs<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TBatch>(this IServiceCollection services, Action<PostgreSqlLeasedJobOptions> configure)
        where TBatch : class, ILeasedJobBatch
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if (services.Any(static descriptor => descriptor.ServiceType == typeof(PostgreSqlLeasedJobOptions)))
        {
            throw new InvalidOperationException("The PostgreSQL leased job runner is already registered.");
        }

        var options = new PostgreSqlLeasedJobOptions();
        configure(options);
        options.Validate();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(options);
        services.AddScoped<ILeasedJobBatch, TBatch>();
        services.AddHostedService<PostgreSqlLeasedJobRunner>();
        return services;
    }
}
