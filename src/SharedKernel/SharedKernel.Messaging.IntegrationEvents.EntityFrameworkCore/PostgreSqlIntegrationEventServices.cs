using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharedKernel.EntityFrameworkCore;
using SharedKernel.Idempotency;
using SharedKernel.Idempotency.EntityFrameworkCore;
using SharedKernel.PostgreSql;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Adds the PostgreSQL services behind <see cref="IntegrationEventRegistration{TContext}" />.
/// </summary>
/// <typeparam name="TContext">The context that owns the messaging components.</typeparam>
internal static class PostgreSqlIntegrationEventServices<TContext>
    where TContext : DbContext
{
    /// <summary>Uses PostgreSQL atomic claims for the context's relay.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    public static void UseAtomicClaims(IServiceCollection services) =>
        services.Replace(ServiceDescriptor.Singleton<
            IIntegrationEventOutboxClaimStrategy<TContext>,
            PostgreSqlIntegrationEventOutboxClaimStrategy<TContext>>());

    /// <summary>Adds the inbox and the duplicate observations of one consumer's inbox scope.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <param name="consumerName">The stable consumer name used by inspection.</param>
    /// <param name="inboxScopePrefix">The exclusive prefix of the consumer's inbox operation scopes.</param>
    /// <param name="tableName">The observation table name in the inbox schema.</param>
    /// <exception cref="ArgumentException">A consumer, scope prefix or table name is invalid.</exception>
    public static void AddInboxDuplicates(IServiceCollection services, string consumerName, string inboxScopePrefix, string tableName)
    {
        IntegrationEventInboxDuplicates.ValidateConsumer(consumerName);
        ArgumentException.ThrowIfNullOrWhiteSpace(inboxScopePrefix);
        if (!PostgreSqlIdentifier.IsUnquoted(tableName))
        {
            throw new ArgumentException("The observation table name must be an unquoted PostgreSQL identifier.", nameof(tableName));
        }

        var scopePrefix = IdempotencyScope.From(inboxScopePrefix).Value;
        services.AddIdempotencyStore<TContext>();
        services.AddOptions<IntegrationEventInboxDuplicateOptions<TContext>>()
            .Configure(options => options.Bind(consumerName, scopePrefix, tableName))
            .ValidateOnStart();
        services.TryAddScoped(provider => new IntegrationEventInboxDuplicateRecorder<TContext>(
            provider.GetRequiredService<TContext>(),
            provider.GetRequiredService<IOptions<IntegrationEventInboxDuplicateOptions<TContext>>>().Value));
        services.TryAddScoped<IIntegrationEventDuplicateRecorder>(
            provider => provider.GetRequiredService<IntegrationEventInboxDuplicateRecorder<TContext>>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDbContextConfiguration<TContext>,
            IntegrationEventInboxDuplicateDbContextConfiguration<TContext>>());
    }

    /// <summary>Adds the context-keyed transport producer.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <param name="consumerName">The durable destination queue name.</param>
    /// <exception cref="ArgumentException">The queue name is null, empty, or whitespace.</exception>
    /// <exception cref="InvalidOperationException">The context already has an envelope publisher.</exception>
    public static void AddTransportProducer(IServiceCollection services, string consumerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        if (services.Any(descriptor => descriptor.IsKeyedService
            && descriptor.ServiceType == typeof(IEventEnvelopePublisher)
            && Equals(descriptor.ServiceKey, typeof(TContext))))
        {
            throw new InvalidOperationException("An envelope publisher is already registered for this context.");
        }

        IntegrationEventServices<TContext>.AddStorageOptions(services, configureStorage: null);
        services.TryAddSingleton(TimeProvider.System);
        IntegrationEventServices<TContext>.AddTransportMapping(services);
        services.AddKeyedScoped<IEventEnvelopePublisher>(
            typeof(TContext),
            (serviceProvider, _) => new PostgreSqlIntegrationEventTransportPublisher<TContext>(
                serviceProvider.GetRequiredService<TContext>(),
                serviceProvider.GetRequiredService<TimeProvider>(),
                consumerName));
    }

    /// <summary>Adds the context's transport consumer without hosting it.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <param name="consumerName">The durable queue name.</param>
    /// <param name="configureOptions">Optional consumer polling configuration.</param>
    /// <exception cref="ArgumentException">The queue name is null, empty, or whitespace.</exception>
    /// <exception cref="InvalidOperationException">A consumer is already registered for this context.</exception>
    public static void AddTransportConsumer(
        IServiceCollection services, string consumerName, Action<IntegrationEventOutboxRelayOptions>? configureOptions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        if (HasConsumer(services))
        {
            throw new InvalidOperationException("A transport consumer is already registered for this context.");
        }

        IntegrationEventServices<TContext>.AddStorageOptions(services, configureStorage: null);
        IntegrationEventServices<TContext>.AddDeliveryOptions(services, IntegrationEventOptionsNames.Consumer<TContext>(), configureOptions);
        services.TryAddSingleton(TimeProvider.System);
        IntegrationEventServices<TContext>.AddTransportMapping(services);
        services.AddSingleton(serviceProvider => new PostgreSqlIntegrationEventTransportConsumer<TContext>(
            serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            serviceProvider.GetRequiredService<TimeProvider>(),
            serviceProvider.GetRequiredService<IOptionsMonitor<IntegrationEventOutboxRelayOptions>>(),
            serviceProvider.GetRequiredService<ILogger<PostgreSqlIntegrationEventTransportConsumer<TContext>>>(),
            consumerName));
    }

    /// <summary>Hosts the context's registered transport consumer.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <exception cref="InvalidOperationException">No transport consumer is registered for this context.</exception>
    public static void HostConsumer(IServiceCollection services)
    {
        if (!HasConsumer(services))
        {
            throw new InvalidOperationException("Register a transport consumer before enabling hosted delivery.");
        }

        services.AddHostedService<PostgreSqlIntegrationEventTransportConsumerHostedService<TContext>>();
    }

    private static bool HasConsumer(IServiceCollection services) => services.Any(descriptor => !descriptor.IsKeyedService
        && descriptor.ServiceType == typeof(PostgreSqlIntegrationEventTransportConsumer<TContext>));
}
