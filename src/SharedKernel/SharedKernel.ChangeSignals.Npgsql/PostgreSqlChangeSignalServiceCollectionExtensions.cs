using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>Registers change signals that come from PostgreSQL notices.</summary>
public static class PostgreSqlChangeSignalServiceCollectionExtensions
{
    /// <summary>
    /// Registers the change signal hub for the configured channels, as itself and as <see cref="IChangeSignals"/>, and
    /// <see cref="PostgreSqlChangeListener"/> as the hosted service that feeds it.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the connection string, the channels and the timings.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are incomplete or out of range.</exception>
    /// <exception cref="InvalidOperationException">Change signals, from PostgreSQL or in memory, are already registered.</exception>
    public static IServiceCollection AddPostgreSqlChangeSignals(this IServiceCollection services, Action<PostgreSqlChangeSignalOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if (services.Any(static descriptor => descriptor.ServiceType == typeof(PostgreSqlChangeSignalOptions)))
        {
            throw new InvalidOperationException("The PostgreSQL change signals are already registered.");
        }

        var options = new PostgreSqlChangeSignalOptions();
        configure(options);
        options.Validate();

        _ = services.AddChangeSignalHub(options.Channels, options.SubscriberQueueCapacity);
        services.TryAddSingleton(TimeProvider.System);
        _ = services.AddSingleton(options);
        _ = services.AddHostedService<PostgreSqlChangeListener>();
        return services;
    }
}
