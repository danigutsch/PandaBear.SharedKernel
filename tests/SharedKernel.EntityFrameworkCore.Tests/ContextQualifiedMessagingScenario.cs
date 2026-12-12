using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SharedKernel.Idempotency;
using SharedKernel.Idempotency.EntityFrameworkCore;
using SharedKernel.Messaging;
using SharedKernel.Messaging.IntegrationEvents;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// In-memory host with two messaging contexts (first and second) carrying outbox, inbox, transport and relay registrations, with helpers to enqueue, publish and inspect their storage.
/// </summary>
internal sealed class ContextQualifiedMessagingScenario : IAsyncDisposable
{
    private const string FirstConsumerName = "first-consumer";
    private const string SecondConsumerName = "second-consumer";
    private readonly RecordingEventEnvelopePublisher applicationPublisher;
    private readonly ServiceProvider provider;

    private ContextQualifiedMessagingScenario(
        ServiceProvider provider,
        RecordingEventEnvelopePublisher applicationPublisher)
    {
        this.provider = provider;
        this.applicationPublisher = applicationPublisher;
    }

    /// <summary>
    /// Creates the scenario with transport producers for both contexts and no first-context publisher override.
    /// </summary>
    public static ContextQualifiedMessagingScenario Create()
    {
        return Create(firstPublisher: null, addTransportProducers: true);
    }

    /// <summary>
    /// Creates the scenario with the outbox and idempotency store defaults pointing at TContext.
    /// </summary>
    public static ContextQualifiedMessagingScenario CreateWithDefaultsFor<TContext>()
        where TContext : DbContext
    {
        return Create(firstPublisher: null, addTransportProducers: true, configureDefaults: services =>
        {
            services.AddIntegrationEvents<TContext>().AsDefaultOutbox().AsDefaultInbox();
        });
    }

    /// <summary>
    /// Creates the scenario with the given publisher registered as the first context's keyed envelope publisher.
    /// </summary>
    public static ContextQualifiedMessagingScenario CreateWithFirstPublisher(IEventEnvelopePublisher firstPublisher)
    {
        ArgumentNullException.ThrowIfNull(firstPublisher);

        return Create(firstPublisher, addTransportProducers: true);
    }

    /// <summary>
    /// Creates the scenario without PostgreSQL transport producers, leaving the application publisher as the only publisher.
    /// </summary>
    public static ContextQualifiedMessagingScenario CreateWithoutTransportProducers()
    {
        return Create(firstPublisher: null, addTransportProducers: false);
    }

    /// <summary>Inspects the outbox registrations and ownership of a writer and a separate reader context.</summary>
    public static async ValueTask<(Type DefaultWriter, bool ReaderHasWriter, bool ReaderExcluded, bool WriterExcluded,
        string? ReaderSchema, string? WriterSchema, string? ReaderTable, string? WriterTable)> InspectOutboxReader()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IIntegrationEventSerializer, ComposedMessagingTestIntegrationEventSerializer>();
        services.AddIntegrationEvents<FirstMessagingDbContext>().WithOutbox();
        services.AddIntegrationEvents<OutboxHealthReadDbContext>()
            .WithStorage(options => options.ExcludeOutboxFromMigrations = true)
            .WithOutboxStorage();
        services.AddDbContext<FirstMessagingDbContext>(options => options.UseInMemoryDatabase("outbox-writer")
            .EnableServiceProviderCaching(false));
        services.AddDbContext<OutboxHealthReadDbContext>(options => options.UseInMemoryDatabase("outbox-reader")
            .EnableServiceProviderCaching(false));

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        await using var scope = provider.CreateAsyncScope();
        var defaultWriter = scope.ServiceProvider.GetRequiredService<IIntegrationEventOutbox>();
        var readerWriter = scope.ServiceProvider.GetKeyedService<IIntegrationEventOutbox>(typeof(OutboxHealthReadDbContext));
        var writer = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>()
            .GetService<IDesignTimeModel>().Model.FindEntityType(typeof(IntegrationEventOutboxMessage)).ShouldNotBeNull();
        var reader = scope.ServiceProvider.GetRequiredService<OutboxHealthReadDbContext>()
            .GetService<IDesignTimeModel>().Model.FindEntityType(typeof(IntegrationEventOutboxMessage)).ShouldNotBeNull();

        return (defaultWriter.GetType().GetGenericArguments().ShouldHaveSingleItem(), readerWriter is not null,
            reader.IsTableExcludedFromMigrations(), writer.IsTableExcludedFromMigrations(), reader.GetSchema(),
            writer.GetSchema(), reader.GetTableName(), writer.GetTableName());
    }

    private static ContextQualifiedMessagingScenario Create(
        IEventEnvelopePublisher? firstPublisher,
        bool addTransportProducers,
        Action<IServiceCollection>? configureDefaults = null)
    {
        var services = new ServiceCollection();
        var firstDatabaseName = $"first-{Guid.CreateVersion7():N}";
        var secondDatabaseName = $"second-{Guid.CreateVersion7():N}";
        var applicationPublisher = new RecordingEventEnvelopePublisher();
        services.AddLogging();
        services.AddSingleton<IEventEnvelopePublisher>(applicationPublisher);
        services.AddSingleton<IIntegrationEventSerializer, ComposedMessagingTestIntegrationEventSerializer>();
        services.AddKeyedSingleton<IIntegrationEventSerializer>(
            typeof(FirstMessagingDbContext),
            new ContextQualifiedMessagingTestIntegrationEventSerializer(
                ContextQualifiedMessagingTestIntegrationEventSerializer.FirstPayload));
        services.AddKeyedSingleton<IIntegrationEventSerializer>(
            typeof(SecondMessagingDbContext),
            new ContextQualifiedMessagingTestIntegrationEventSerializer(
                ContextQualifiedMessagingTestIntegrationEventSerializer.SecondPayload));
        var firstRegistration = services.AddIntegrationEvents<FirstMessagingDbContext>().WithStorage(options =>
        {
            options.Schema = "first_messaging";
            options.OutboxTableName = "first_outbox";
            options.TransportTableName = "first_transport";
        }).WithOutbox();
        var secondRegistration = services.AddIntegrationEvents<SecondMessagingDbContext>().WithStorage(options =>
        {
            options.Schema = "second_messaging";
            options.OutboxTableName = "second_outbox";
            options.TransportTableName = "second_transport";
        }).WithOutbox();
        firstRegistration.WithInbox(options =>
        {
            options.Schema = "first_messaging";
            options.TableName = "first_inbox";
        });
        secondRegistration.WithInbox(options =>
        {
            options.Schema = "second_messaging";
            options.TableName = "second_inbox";
        });
        if (addTransportProducers)
        {
            firstRegistration.WithPostgreSqlTransportProducer(FirstConsumerName);
            secondRegistration.WithPostgreSqlTransportProducer(SecondConsumerName);
        }
        firstRegistration.WithPostgreSqlTransportConsumer(FirstConsumerName, options => options.BatchSize = 3);
        secondRegistration.WithPostgreSqlTransportConsumer(SecondConsumerName, options => options.BatchSize = 4);
        if (firstPublisher is not null)
        {
            services.AddKeyedScoped(typeof(FirstMessagingDbContext), (_, _) => firstPublisher);
        }
        firstRegistration.WithOutboxRelay(options =>
        {
            options.BatchSize = 1;
            options.StorePublishExceptionMessage = true;
        });
        secondRegistration.WithOutboxRelay(options => options.BatchSize = 2);
        configureDefaults?.Invoke(services);
        services.AddDbContext<FirstMessagingDbContext>(options =>
            options.UseInMemoryDatabase(firstDatabaseName));
        services.AddDbContext<SecondMessagingDbContext>(options =>
            options.UseInMemoryDatabase(secondDatabaseName));

        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });

        return new ContextQualifiedMessagingScenario(provider, applicationPublisher);
    }

    /// <summary>Resolves the unkeyed outbox and store and reports which registered context each one belongs to.</summary>
    public (Type? Outbox, Type? IdempotencyStore) ResolveDefaultContexts()
    {
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var outbox = services.GetRequiredService<IIntegrationEventOutbox>();
        var store = services.GetRequiredService<IIdempotencyStore>();
        Type[] contexts = [typeof(FirstMessagingDbContext), typeof(SecondMessagingDbContext)];

        return (
            contexts.SingleOrDefault(context => ReferenceEquals(outbox, services.GetRequiredKeyedService<IIntegrationEventOutbox>(context))),
            contexts.SingleOrDefault(context => ReferenceEquals(store, services.GetRequiredKeyedService<IIdempotencyStore>(context))));
    }

    /// <summary>Resolves only the unkeyed outbox.</summary>
    public void ResolveDefaultOutbox()
    {
        using var scope = provider.CreateScope();
        _ = scope.ServiceProvider.GetRequiredService<IIntegrationEventOutbox>();
    }

    /// <summary>Resolves only the unkeyed idempotency store.</summary>
    public void ResolveDefaultIdempotencyStore()
    {
        using var scope = provider.CreateScope();
        _ = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
    }

    /// <summary>
    /// Registers a transport producer before an application publisher added with TryAdd, publishes one envelope through the unkeyed publisher and returns how many the application publisher received and how many transport messages were stored.
    /// </summary>
    public static async ValueTask<(int ApplicationPublished, int TransportCount)> PublishWithApplicationRegisteredAfterProducer(
        CancellationToken ct)
    {
        var services = new ServiceCollection();
        var applicationPublisher = new RecordingEventEnvelopePublisher();
        services.AddIntegrationEvents<DefaultMessagingDbContext>().WithPostgreSqlTransportProducer("producer-first");
        services.TryAddScoped<IEventEnvelopePublisher>(_ => applicationPublisher);
        services.AddDbContext<DefaultMessagingDbContext>(options =>
            options.UseInMemoryDatabase($"producer-first-{Guid.CreateVersion7():N}")
                .EnableServiceProviderCaching(false));
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        await using var scope = provider.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        await publisher.Publish(TransportEnvelopeFactory.Create("application-event"), ct);
        var dbContext = scope.ServiceProvider.GetRequiredService<DefaultMessagingDbContext>();
        _ = await dbContext.SaveChangesAsync(ct);

        return (
            applicationPublisher.Published.Count,
            await dbContext.Set<IntegrationEventTransportMessage>().CountAsync(ct));
    }

    /// <summary>
    /// Number of envelopes the application publisher has received.
    /// </summary>
    public int GetApplicationPublishedCount() => applicationPublisher.Published.Count;

    /// <summary>
    /// Enqueues one event in each context's keyed outbox and returns the event ids per context.
    /// </summary>
    public async ValueTask<(Guid[] First, Guid[] Second)> EnqueueInEachContext(CancellationToken ct)
    {
        return await EnqueueInEachContext(1, ct);
    }

    /// <summary>
    /// Enqueues the given number of events in each context's keyed outbox, saves both contexts and returns the event ids per context.
    /// </summary>
    public async ValueTask<(Guid[] First, Guid[] Second)> EnqueueInEachContext(int countPerContext, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(countPerContext);

        await using var scope = provider.CreateAsyncScope();
        var firstOutbox = scope.ServiceProvider.GetRequiredKeyedService<IIntegrationEventOutbox>(typeof(FirstMessagingDbContext));
        var secondOutbox = scope.ServiceProvider.GetRequiredKeyedService<IIntegrationEventOutbox>(typeof(SecondMessagingDbContext));
        var occurredAt = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);
        var firstEventIds = new Guid[countPerContext];
        var secondEventIds = new Guid[countPerContext];

        for (var index = 0; index < countPerContext; index++)
        {
            firstEventIds[index] = Guid.CreateVersion7();
            secondEventIds[index] = Guid.CreateVersion7();
            await firstOutbox.Enqueue(new ComposedMessagingTestIntegrationEvent(firstEventIds[index], occurredAt), ct);
            await secondOutbox.Enqueue(new ComposedMessagingTestIntegrationEvent(secondEventIds[index], occurredAt), ct);
        }

        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        _ = await firstDbContext.SaveChangesAsync(ct);
        _ = await secondDbContext.SaveChangesAsync(ct);

        return (firstEventIds, secondEventIds);
    }

    /// <summary>
    /// Counts the outbox messages stored by each context.
    /// </summary>
    public async ValueTask<(int First, int Second)> CountOutboxMessages(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        var firstCount = await firstDbContext.Set<IntegrationEventOutboxMessage>().CountAsync(ct);
        var secondCount = await secondDbContext.Set<IntegrationEventOutboxMessage>().CountAsync(ct);

        return (firstCount, secondCount);
    }

    /// <summary>
    /// Reads the payload of the only outbox message in each context.
    /// </summary>
    public async ValueTask<(string? First, string? Second)> GetSingleOutboxPayloads(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        var firstPayload = await firstDbContext.Set<IntegrationEventOutboxMessage>()
            .Select(message => message.Payload)
            .SingleAsync(ct);
        var secondPayload = await secondDbContext.Set<IntegrationEventOutboxMessage>()
            .Select(message => message.Payload)
            .SingleAsync(ct);

        return (firstPayload, secondPayload);
    }

    /// <summary>
    /// Reads the payload of the only outbox message in the second context.
    /// </summary>
    public async ValueTask<string?> GetSecondOutboxPayload(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();

        return await secondDbContext.Set<IntegrationEventOutboxMessage>()
            .Select(message => message.Payload)
            .SingleAsync(ct);
    }

    /// <summary>
    /// Enqueues an event through the domain-event outbox while the second context is the current save context, then saves that context.
    /// </summary>
    public async ValueTask EnqueueDomainEventInSecondContext(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<IDomainEventIntegrationEventOutbox>();
        var integrationEvent = new ComposedMessagingTestIntegrationEvent(
            Guid.CreateVersion7(),
            new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero));

        using (CurrentSaveChangesDbContext.Enter(dbContext))
        {
            await outbox.Enqueue(integrationEvent, ct);
        }

        _ = await dbContext.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Starts one idempotent operation in each context's keyed idempotency store.
    /// </summary>
    public async ValueTask StartIdempotentOperationsInEachContext(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var firstStore = scope.ServiceProvider.GetRequiredKeyedService<IIdempotencyStore>(typeof(FirstMessagingDbContext));
        var secondStore = scope.ServiceProvider.GetRequiredKeyedService<IIdempotencyStore>(typeof(SecondMessagingDbContext));
        var startedAt = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);

        _ = await firstStore.TryStart(CreateOperation("first"), startedAt, null, ct);
        _ = await secondStore.TryStart(CreateOperation("second"), startedAt, null, ct);
    }

    /// <summary>
    /// Counts the idempotency entries stored by each context.
    /// </summary>
    public async ValueTask<(int First, int Second)> CountIdempotencyEntries(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        var firstCount = await firstDbContext.Set<IdempotencyEntryEntity>().CountAsync(ct);
        var secondCount = await secondDbContext.Set<IdempotencyEntryEntity>().CountAsync(ct);

        return (firstCount, secondCount);
    }

    /// <summary>
    /// Publishes one envelope through each context's keyed publisher and saves both contexts.
    /// </summary>
    public async ValueTask PublishTransportMessagesInEachContext(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var firstPublisher = scope.ServiceProvider.GetRequiredKeyedService<IEventEnvelopePublisher>(typeof(FirstMessagingDbContext));
        var secondPublisher = scope.ServiceProvider.GetRequiredKeyedService<IEventEnvelopePublisher>(typeof(SecondMessagingDbContext));
        await firstPublisher.Publish(TransportEnvelopeFactory.Create("first-event"), ct);
        await secondPublisher.Publish(TransportEnvelopeFactory.Create("second-event"), ct);

        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        _ = await firstDbContext.SaveChangesAsync(ct);
        _ = await secondDbContext.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Reads the consumer name of the only transport message in each context.
    /// </summary>
    public async ValueTask<(string First, string Second)> GetTransportDestinations(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        var firstDestination = await firstDbContext.Set<IntegrationEventTransportMessage>()
            .Select(message => message.ConsumerName)
            .SingleAsync(ct);
        var secondDestination = await secondDbContext.Set<IntegrationEventTransportMessage>()
            .Select(message => message.ConsumerName)
            .SingleAsync(ct);

        return (firstDestination, secondDestination);
    }

    /// <summary>
    /// Reads the event id of the only transport message in each context.
    /// </summary>
    public async ValueTask<(string First, string Second)> GetTransportEventIds(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        var firstEventId = await firstDbContext.Set<IntegrationEventTransportMessage>()
            .Select(message => message.EventId)
            .SingleAsync(ct);
        var secondEventId = await secondDbContext.Set<IntegrationEventTransportMessage>()
            .Select(message => message.EventId)
            .SingleAsync(ct);

        return (firstEventId, secondEventId);
    }

    /// <summary>
    /// Publishes one envelope through the unkeyed publisher and returns how many the application publisher received and how many transport messages each context stored.
    /// </summary>
    public async ValueTask<(int ApplicationPublished, int FirstTransport, int SecondTransport)> PublishThroughApplicationPublisher(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        await publisher.Publish(TransportEnvelopeFactory.Create("application-event"), ct);
        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();

        return (
            applicationPublisher.Published.Count,
            await firstDbContext.Set<IntegrationEventTransportMessage>().CountAsync(ct),
            await secondDbContext.Set<IntegrationEventTransportMessage>().CountAsync(ct));
    }

    /// <summary>
    /// Resolves both PostgreSQL transport consumers and returns the batch size configured for each context.
    /// </summary>
    public (int First, int Second) GetTransportConsumerBatchSizes()
    {
        _ = provider.GetRequiredService<PostgreSqlIntegrationEventTransportConsumer<FirstMessagingDbContext>>();
        _ = provider.GetRequiredService<PostgreSqlIntegrationEventTransportConsumer<SecondMessagingDbContext>>();
        var options = provider.GetRequiredService<IOptionsMonitor<IntegrationEventOutboxRelayOptions>>();

        return (
            options.Get(IntegrationEventOptionsNames.Consumer<FirstMessagingDbContext>()).BatchSize,
            options.Get(IntegrationEventOptionsNames.Consumer<SecondMessagingDbContext>()).BatchSize);
    }

    /// <summary>
    /// Enqueues one event per context, runs each context's relay for one message and returns the enqueued event ids.
    /// </summary>
    public async ValueTask<(Guid First, Guid Second)> PublishEachOutboxThroughItsRelay(CancellationToken ct)
    {
        var eventIds = await EnqueueInEachContext(ct);
        var firstRelay = provider.GetRequiredService<EfIntegrationEventOutboxRelay<FirstMessagingDbContext>>();
        var secondRelay = provider.GetRequiredService<EfIntegrationEventOutboxRelay<SecondMessagingDbContext>>();
        _ = await firstRelay.PublishPending(1, ct);
        _ = await secondRelay.PublishPending(1, ct);

        return (eventIds.First[0], eventIds.Second[0]);
    }

    /// <summary>
    /// Enqueues one event in the first context's outbox and saves it.
    /// </summary>
    public async ValueTask EnqueueInFirstContext(CancellationToken ct)
    {
        _ = await EnqueueInFirstContext(workflowCorrelationId: null, ct);
    }

    /// <summary>
    /// Enqueues one event with optional workflow correlation in the first context, saves it, and returns its event ID.
    /// </summary>
    public async ValueTask<Guid> EnqueueInFirstContext(Guid? workflowCorrelationId, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredKeyedService<IIntegrationEventOutbox>(typeof(FirstMessagingDbContext));
        var integrationEvent = new ComposedMessagingTestIntegrationEvent(
            Guid.CreateVersion7(),
            new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero));
        if (workflowCorrelationId is { } id)
        {
            await outbox.Enqueue(integrationEvent, id, ct);
        }
        else
        {
            await outbox.Enqueue(integrationEvent, ct);
        }

        var dbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        _ = await dbContext.SaveChangesAsync(ct);
        return integrationEvent.EventId;
    }

    /// <summary>Reads one bounded page of pending delivery metadata from the first context's outbox.</summary>
    public async ValueTask<IntegrationEventDeliveryPage> ReadFirstOutbox(IntegrationEventDeliveryFilter filter, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        return await IntegrationEventDeliveryInspection.ReadOutbox(dbContext, filter, limit: 10, cursor: null, ct);
    }

    /// <summary>Reads one bounded page of first-context transport metadata for the requested consumer.</summary>
    public async ValueTask<IntegrationEventDeliveryPage> ReadFirstTransport(
        string consumerName, IntegrationEventDeliveryFilter filter, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        return await IntegrationEventDeliveryInspection.ReadTransport(dbContext, consumerName, filter, limit: 10, cursor: null, ct);
    }

    /// <summary>
    /// Runs the first context's relay for one message and returns the number published.
    /// </summary>
    public async ValueTask<int> PublishFirstRelay(CancellationToken ct)
    {
        var relay = provider.GetRequiredService<EfIntegrationEventOutboxRelay<FirstMessagingDbContext>>();

        return await relay.PublishPending(1, ct);
    }

    /// <summary>
    /// Reads the published time, attempts, last error and claim owner and expiry of the first context's only outbox message.
    /// </summary>
    public async ValueTask<(DateTimeOffset? PublishedAt, int Attempts, string? LastError, string? ClaimedBy, DateTimeOffset? ClaimedUntil)> GetFirstOutboxState(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var message = await dbContext.Set<IntegrationEventOutboxMessage>().SingleAsync(ct);

        return (message.PublishedAt, message.PublishAttempts, message.LastPublishError, message.ClaimedBy, message.ClaimedUntil);
    }

    /// <summary>
    /// Enqueues two events per context, publishes with each relay's own options and returns the transport message count per context.
    /// </summary>
    public async ValueTask<(int First, int Second)> PublishUsingContextRelayOptions(CancellationToken ct)
    {
        await EnqueueInEachContext(2, ct);
        var firstRelay = provider.GetRequiredService<EfIntegrationEventOutboxRelay<FirstMessagingDbContext>>();
        var secondRelay = provider.GetRequiredService<EfIntegrationEventOutboxRelay<SecondMessagingDbContext>>();
        _ = await firstRelay.PublishPending(ct);
        _ = await secondRelay.PublishPending(ct);

        await using var scope = provider.CreateAsyncScope();
        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();
        var firstCount = await firstDbContext.Set<IntegrationEventTransportMessage>().CountAsync(ct);
        var secondCount = await secondDbContext.Set<IntegrationEventTransportMessage>().CountAsync(ct);

        return (firstCount, secondCount);
    }

    /// <summary>
    /// Reads the outbox, transport and inbox schema and table names mapped for the first context.
    /// </summary>
    public async ValueTask<(string OutboxSchema, string OutboxTable, string TransportSchema, string TransportTable, string InboxSchema, string InboxTable)> GetFirstStorageMappings()
    {
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();

        return GetStorageMappings(dbContext);
    }

    /// <summary>
    /// Reads the outbox, transport and inbox schema and table names mapped for the second context.
    /// </summary>
    public async ValueTask<(string OutboxSchema, string OutboxTable, string TransportSchema, string TransportTable, string InboxSchema, string InboxTable)> GetSecondStorageMappings()
    {
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();

        return GetStorageMappings(dbContext);
    }

    /// <summary>
    /// Reads the outbox, transport and inbox schema and table names mapped for a context registered with default storage options.
    /// </summary>
    public static async ValueTask<(string OutboxSchema, string OutboxTable, string TransportSchema, string TransportTable, string InboxSchema, string InboxTable)> GetDefaultStorageMappings()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IIntegrationEventSerializer, ComposedMessagingTestIntegrationEventSerializer>();
        services.AddIntegrationEvents<DefaultMessagingDbContext>()
            .WithOutbox()
            .WithInbox()
            .WithPostgreSqlTransportProducer("default-consumer");
        services.AddDbContext<DefaultMessagingDbContext>(options =>
            options.UseInMemoryDatabase($"default-{Guid.CreateVersion7():N}")
                .EnableServiceProviderCaching(false));
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<DefaultMessagingDbContext>();

        return GetStorageMappings(dbContext);
    }

    /// <summary>
    /// Registers separate outbox and transport schemas, then returns the mapped schema and table names and the PostgreSQL claim SQL for each.
    /// </summary>
    public static async ValueTask<(string OutboxSchema, string OutboxTable, string TransportSchema, string TransportTable, string OutboxSql, string TransportSql)> GetSplitSchemaStorage()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IIntegrationEventSerializer, ComposedMessagingTestIntegrationEventSerializer>();
        services.AddIntegrationEvents<SplitSchemaMessagingDbContext>()
            .WithStorage(options =>
            {
                options.Schema = "fallback_messaging";
                options.OutboxSchema = "branding";
                options.OutboxTableName = "outbox_messages";
                options.TransportSchema = "messaging";
                options.TransportTableName = "transport_messages";
                options.ExcludeTransportFromMigrations = true;
            })
            .WithOutbox()
            .WithPostgreSqlTransportProducer("split-schema-consumer");
        services.AddDbContext<SplitSchemaMessagingDbContext>(options =>
            options.UseInMemoryDatabase($"split-schema-{Guid.CreateVersion7():N}")
                .EnableServiceProviderCaching(false));
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SplitSchemaMessagingDbContext>();
        var outbox = dbContext.Model.FindEntityType(typeof(IntegrationEventOutboxMessage)).ShouldNotBeNull();
        var transport = dbContext.GetService<IDesignTimeModel>().Model
            .FindEntityType(typeof(IntegrationEventTransportMessage))
            .ShouldNotBeNull();

        return (
            outbox.GetSchema().ShouldNotBeNull(),
            outbox.GetTableName().ShouldNotBeNull(),
            transport.GetSchema().ShouldNotBeNull(),
            transport.GetTableName().ShouldNotBeNull(),
            PostgreSqlIntegrationEventOutboxClaimStrategy<SplitSchemaMessagingDbContext>.CreateClaimSql(outbox),
            PostgreSqlIntegrationEventTransportClaimSql.CreateClaimSql(transport));
    }

    /// <summary>
    /// Reports whether a split-schema transport table is excluded from migrations.
    /// </summary>
    public static async ValueTask<bool> IsSplitSchemaTransportExcludedFromMigrations()
    {
        var services = new ServiceCollection();
        services.AddIntegrationEvents<SplitSchemaMessagingDbContext>()
            .WithStorage(options =>
            {
                options.TransportSchema = "messaging";
                options.TransportTableName = "transport_messages";
                options.ExcludeTransportFromMigrations = true;
            })
            .WithTransportStorage();
        services.AddDbContext<SplitSchemaMessagingDbContext>(options =>
            options.UseInMemoryDatabase($"split-schema-ownership-{Guid.CreateVersion7():N}")
                .EnableServiceProviderCaching(false));
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SplitSchemaMessagingDbContext>();
        var transport = dbContext.GetService<IDesignTimeModel>().Model
            .FindEntityType(typeof(IntegrationEventTransportMessage))
            .ShouldNotBeNull();

        return transport.IsTableExcludedFromMigrations();
    }

    /// <summary>
    /// Returns the PostgreSQL claim SQL generated for the outbox and transport tables of each context.
    /// </summary>
    public async ValueTask<(string FirstOutbox, string FirstTransport, string SecondOutbox, string SecondTransport)> GetClaimSql()
    {
        await using var scope = provider.CreateAsyncScope();
        var firstDbContext = scope.ServiceProvider.GetRequiredService<FirstMessagingDbContext>();
        var secondDbContext = scope.ServiceProvider.GetRequiredService<SecondMessagingDbContext>();

        return (
            PostgreSqlIntegrationEventOutboxClaimStrategy<FirstMessagingDbContext>.CreateClaimSql(
                firstDbContext.Model.FindEntityType(typeof(IntegrationEventOutboxMessage)).ShouldNotBeNull()),
            PostgreSqlIntegrationEventTransportClaimSql.CreateClaimSql(
                firstDbContext.Model.FindEntityType(typeof(IntegrationEventTransportMessage)).ShouldNotBeNull()),
            PostgreSqlIntegrationEventOutboxClaimStrategy<SecondMessagingDbContext>.CreateClaimSql(
                secondDbContext.Model.FindEntityType(typeof(IntegrationEventOutboxMessage)).ShouldNotBeNull()),
            PostgreSqlIntegrationEventTransportClaimSql.CreateClaimSql(
                secondDbContext.Model.FindEntityType(typeof(IntegrationEventTransportMessage)).ShouldNotBeNull()));
    }

    private static (string OutboxSchema, string OutboxTable, string TransportSchema, string TransportTable, string InboxSchema, string InboxTable) GetStorageMappings(DbContext dbContext)
    {
        var outbox = dbContext.Model.FindEntityType(typeof(IntegrationEventOutboxMessage)).ShouldNotBeNull();
        var transport = dbContext.Model.FindEntityType(typeof(IntegrationEventTransportMessage)).ShouldNotBeNull();
        var inbox = dbContext.Model.FindEntityType(typeof(IdempotencyEntryEntity)).ShouldNotBeNull();

        return (
            outbox.GetSchema().ShouldNotBeNull(),
            outbox.GetTableName().ShouldNotBeNull(),
            transport.GetSchema().ShouldNotBeNull(),
            transport.GetTableName().ShouldNotBeNull(),
            inbox.GetSchema().ShouldNotBeNull(),
            inbox.GetTableName().ShouldNotBeNull());
    }

    private static IdempotencyOperation CreateOperation(string key) => new(
        IdempotencyScope.From("sharedkernel.tests.composed"),
        IdempotencyKey.From(key));

    /// <summary>
    /// Disposes the service provider.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await provider.DisposeAsync();
    }
}
