using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharedKernel.Idempotency.EntityFrameworkCore;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Composes integration-event persistence and delivery for one context.
/// </summary>
/// <typeparam name="TContext">The context that owns the selected messaging components.</typeparam>
public sealed class IntegrationEventRegistration<TContext>
    where TContext : DbContext
{
    private const string DefaultInboxDuplicateTableName = "integration_event_inbox_duplicates";

    private readonly IServiceCollection services;

    /// <summary>
    /// Creates a registration builder over the service collection.
    /// </summary>
    /// <param name="services">Collection that receives the registrations.</param>
    internal IntegrationEventRegistration(IServiceCollection services)
    {
        this.services = services;
    }

    /// <summary>
    /// Configures the context's integration-event tables: schemas, table names and migration ownership.
    /// </summary>
    /// <param name="configureStorage">The delegate that configures the context's integration-event tables.</param>
    /// <returns>This registration builder.</returns>
    /// <remarks>Unconfigured storage uses the <c>messaging</c> schema and the default table names.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="configureStorage" /> is <see langword="null" />.</exception>
    public IntegrationEventRegistration<TContext> WithStorage(Action<IntegrationEventStorageOptions> configureStorage)
    {
        ArgumentNullException.ThrowIfNull(configureStorage);

        IntegrationEventServices<TContext>.AddStorageOptions(services, configureStorage);

        return this;
    }

    /// <summary>
    /// Registers the context's outbox writer and maps its outbox table.
    /// </summary>
    /// <returns>This registration builder.</returns>
    /// <remarks>
    /// The outbox is keyed by <c>typeof(TContext)</c>. It is also the unkeyed outbox when it is the only context registered
    /// or the one chosen with <see cref="AsDefaultOutbox" />.
    /// </remarks>
    public IntegrationEventRegistration<TContext> WithOutbox()
    {
        IntegrationEventServices<TContext>.AddOutbox(services);

        return this;
    }

    /// <summary>
    /// Maps the outbox table in the context without registering a writer or a relay, for a context that only reads it.
    /// </summary>
    /// <returns>This registration builder.</returns>
    /// <remarks>Set <see cref="IntegrationEventStorageOptions.ExcludeOutboxFromMigrations" /> through <see cref="WithStorage" /> when another context owns the table.</remarks>
    public IntegrationEventRegistration<TContext> WithOutboxStorage()
    {
        IntegrationEventServices<TContext>.AddStorageOptions(services, configureStorage: null);
        IntegrationEventServices<TContext>.AddOutboxMapping(services);

        return this;
    }

    /// <summary>
    /// Maps the transport table in the context without registering a producer or a consumer.
    /// </summary>
    /// <returns>This registration builder.</returns>
    /// <remarks>Set <see cref="IntegrationEventStorageOptions.ExcludeTransportFromMigrations" /> through <see cref="WithStorage" /> when another context owns the table.</remarks>
    public IntegrationEventRegistration<TContext> WithTransportStorage()
    {
        IntegrationEventServices<TContext>.AddStorageOptions(services, configureStorage: null);
        IntegrationEventServices<TContext>.AddTransportMapping(services);

        return this;
    }

    /// <summary>
    /// Makes this context's outbox the one resolved without a context key when several contexts share a host.
    /// </summary>
    /// <returns>This registration builder.</returns>
    public IntegrationEventRegistration<TContext> AsDefaultOutbox()
    {
        IntegrationEventServices<TContext>.ChooseDefaultOutbox(services);

        return this;
    }

    /// <summary>
    /// Registers the context's inbox idempotency store.
    /// </summary>
    /// <param name="configureStorage">Optional context-specific idempotency storage configuration.</param>
    /// <returns>This registration builder.</returns>
    /// <remarks>
    /// The store is keyed by <c>typeof(TContext)</c>. It is also the unkeyed store when it is the only context registered
    /// or the one chosen with <see cref="AsDefaultInbox" />.
    /// </remarks>
    public IntegrationEventRegistration<TContext> WithInbox(Action<IdempotencyStorageOptions>? configureStorage = null)
    {
        if (configureStorage is null)
        {
            services.AddIdempotencyStore<TContext>();
        }
        else
        {
            services.AddIdempotencyStore<TContext>(configureStorage);
        }

        return this;
    }

    /// <summary>
    /// Makes this context's inbox idempotency store the one resolved without a context key when several contexts share
    /// a host.
    /// </summary>
    /// <returns>This registration builder.</returns>
    public IntegrationEventRegistration<TContext> AsDefaultInbox()
    {
        services.UseDefaultIdempotencyStore<TContext>();

        return this;
    }

    /// <summary>
    /// Registers the context's inbox and opts one consumer's PostgreSQL inbox scope into retaining completed duplicate
    /// observations.
    /// </summary>
    /// <param name="consumerName">The stable consumer name used by inspection.</param>
    /// <param name="inboxScopePrefix">The exclusive prefix of the inbox operation scopes owned by the consumer.</param>
    /// <param name="tableName">The observation table name in the inbox schema.</param>
    /// <returns>This registration builder.</returns>
    /// <remarks>
    /// Keep the binding stable across deployments and use a single table name for the context. Distinct bindings cannot
    /// overlap. Apply a migration for the observation table before explicitly recording completed skips.
    /// </remarks>
    /// <exception cref="ArgumentException">A consumer, scope prefix or table name is invalid.</exception>
    public IntegrationEventRegistration<TContext> WithPostgreSqlInboxDuplicates(
        string consumerName,
        string inboxScopePrefix,
        string tableName = DefaultInboxDuplicateTableName)
    {
        PostgreSqlIntegrationEventServices<TContext>.AddInboxDuplicates(services, consumerName, inboxScopePrefix, tableName);

        return this;
    }

    /// <summary>
    /// Registers the context's outbox relay with provider-neutral claims, which rely on concurrency tokens to detect
    /// competing relays, and hosts it.
    /// </summary>
    /// <param name="configureOptions">Optional relay configuration.</param>
    /// <returns>This registration builder.</returns>
    /// <remarks>
    /// The relay prefers the envelope publisher keyed by <c>typeof(TContext)</c>, then requires an unkeyed application
    /// publisher. The hosted relay does not run while the process generates OpenAPI documents or when
    /// <see cref="IntegrationEventOutboxRelayOptions.PublishInBackground" /> is <see langword="false" />.
    /// Use <see cref="WithPostgreSqlOutboxRelay" /> for a PostgreSQL context.
    /// </remarks>
    public IntegrationEventRegistration<TContext> WithOutboxRelay(Action<IntegrationEventOutboxRelayOptions>? configureOptions = null)
    {
        IntegrationEventServices<TContext>.AddOutboxRelay(services, configureOptions);
        services.TryAddSingleton<IIntegrationEventOutboxClaimStrategy<TContext>, EfIntegrationEventOutboxClaimStrategy<TContext>>();

        return this;
    }

    /// <summary>
    /// Registers the context's outbox relay with PostgreSQL <c>FOR UPDATE SKIP LOCKED</c> atomic claims and hosts it.
    /// </summary>
    /// <param name="configureOptions">Optional relay configuration.</param>
    /// <returns>This registration builder.</returns>
    /// <remarks>
    /// The relay prefers the envelope publisher keyed by <c>typeof(TContext)</c>, then requires an unkeyed application
    /// publisher. The hosted relay does not run while the process generates OpenAPI documents or when
    /// <see cref="IntegrationEventOutboxRelayOptions.PublishInBackground" /> is <see langword="false" />.
    /// The context must use the Npgsql EF Core provider.
    /// </remarks>
    public IntegrationEventRegistration<TContext> WithPostgreSqlOutboxRelay(Action<IntegrationEventOutboxRelayOptions>? configureOptions = null)
    {
        IntegrationEventServices<TContext>.AddOutboxRelay(services, configureOptions);
        PostgreSqlIntegrationEventServices<TContext>.UseAtomicClaims(services);

        return this;
    }

    /// <summary>
    /// Registers a context-keyed PostgreSQL transport producer without replacing the application dispatcher.
    /// </summary>
    /// <param name="consumerName">The durable destination queue name.</param>
    /// <returns>This registration builder.</returns>
    /// <remarks>The producer is registered only as an <see cref="IEventEnvelopePublisher" /> keyed by <c>typeof(TContext)</c>.</remarks>
    /// <exception cref="ArgumentException">The queue name is null, empty, or whitespace.</exception>
    /// <exception cref="InvalidOperationException">The context already has an envelope publisher.</exception>
    public IntegrationEventRegistration<TContext> WithPostgreSqlTransportProducer(string consumerName)
    {
        PostgreSqlIntegrationEventServices<TContext>.AddTransportProducer(services, consumerName);

        return this;
    }

    /// <summary>
    /// Registers a PostgreSQL queue consumer without starting background delivery.
    /// </summary>
    /// <param name="consumerName">The durable queue name.</param>
    /// <param name="configureOptions">Optional consumer polling configuration.</param>
    /// <returns>This registration builder.</returns>
    /// <remarks>The consumer requires an unkeyed application <see cref="IEventEnvelopePublisher" />; <see cref="WithHostedConsumer" /> starts it.</remarks>
    /// <exception cref="ArgumentException">The queue name is null, empty, or whitespace.</exception>
    /// <exception cref="InvalidOperationException">A consumer is already registered for this context.</exception>
    public IntegrationEventRegistration<TContext> WithPostgreSqlTransportConsumer(
        string consumerName,
        Action<IntegrationEventOutboxRelayOptions>? configureOptions = null)
    {
        PostgreSqlIntegrationEventServices<TContext>.AddTransportConsumer(services, consumerName, configureOptions);

        return this;
    }

    /// <summary>
    /// Enables background delivery in the host that owns this context's registered consumer.
    /// </summary>
    /// <returns>This registration builder.</returns>
    /// <remarks>The hosted consumer does not run while the process generates OpenAPI documents.</remarks>
    /// <exception cref="InvalidOperationException">No transport consumer is registered for this context.</exception>
    public IntegrationEventRegistration<TContext> WithHostedConsumer()
    {
        PostgreSqlIntegrationEventServices<TContext>.HostConsumer(services);

        return this;
    }
}
