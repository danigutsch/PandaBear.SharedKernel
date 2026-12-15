# SharedKernel.Messaging.IntegrationEvents

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Typed integration event dispatch abstractions for events crossing bounded-context boundaries.

The core contracts do not reference CloudEvents or transport SDK types.

## Usage

Define typed `IIntegrationEvent` contracts and `IIntegrationEventHandler<TIntegrationEvent>` implementations. Register contracts/consumers with explicit event type names and `JsonTypeInfo<T>` using the service collection extensions. Enqueue through the outbox interfaces; provider persistence and host composition remain separate packages.

## Payload limits

`services.LimitIntegrationEventPayloads(new IntegrationEventPayloadLimits(65536).For<LargeEvent>(8192))` wraps the registered
`IIntegrationEventSerializer` (register it first, for example through the generated registration) in a
`LimitedIntegrationEventSerializer`. A payload whose UTF-8 size is over the limit of its contract (the default for
contracts without their own) throws `InvalidOperationException` that names the event type and never the payload, so an
oversized event fails where it is created and never reaches the outbox. A limit on one field of a contract, such as the
bytes of an embedded image, stays with the contract's own validation.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Messaging.IntegrationEvents`. C# namespace: `SharedKernel.Messaging.IntegrationEvents`. Assembly/project identity: `SharedKernel.Messaging.IntegrationEvents`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Compose EF integration-event storage and delivery

The `PandaBear.SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore` package registers storage and delivery
through one fluent builder per context, `AddIntegrationEvents<TContext>()`. Each `With*` call adds one component; there
are no separate registration methods. No additional package or transport dependency is needed.

A producer host can own an outbox and relay messages to a durable PostgreSQL destination:

```csharp
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

services.AddIntegrationEvents<ProducerDbContext>()
    .WithStorage(storage =>
    {
        storage.OutboxSchema = "producer";
        storage.TransportSchema = "messaging";
        storage.ExcludeTransportFromMigrations = true;
    })
    .WithOutbox()
    .WithPostgreSqlOutboxRelay(options => options.BatchSize = 20)
    .WithPostgreSqlTransportProducer("destination");
```

The outbox and business data must commit in the same owning context transaction. When another
context owns transport migrations, exclude that table from producer migrations as above; one owner
must create it. Omit the exclusion when this context owns the transport table. Unconfigured storage
uses the `messaging` schema and the default table names.

`WithPostgreSqlOutboxRelay` registers the relay with PostgreSQL atomic claims and hosts it; `WithOutboxRelay` does the
same with provider-neutral claims for other providers. The hosted relay stays idle while the process generates OpenAPI
documents, and when `PublishInBackground` is `false`, for a host that registers the relay but leaves delivery to another
process. By default a failed publication stores only the publisher exception type; set `StorePublishExceptionMessage`
to also store the exception message.

A dedicated consumer worker explicitly enables background delivery:

```csharp
services.AddIntegrationEvents<ConsumerDbContext>()
    .WithStorage(storage =>
    {
        storage.TransportSchema = "messaging";
        storage.ExcludeTransportFromMigrations = true;
    })
    .WithInbox(storage => storage.Schema = "consumer")
    .WithPostgreSqlTransportConsumer("destination", options => options.BatchSize = 20)
    .WithHostedConsumer();
```

`WithPostgreSqlTransportConsumer` registers the consumer without starting it. Only the process that
owns delivery should call `WithHostedConsumer`; an API that delegates delivery to a standalone worker
must omit it. Hosting requires a consumer for the same context and is idempotent. The hosted consumer also stays idle
while the process generates OpenAPI documents. The builder rejects a second consumer or producer registration for the
same context instead of silently replacing its queue or destination.

Register each co-hosted module using its own context. Outboxes, inbox stores, transport producers,
storage options, and relay options remain context-qualified. Resolve outbox and inbox interfaces with
`GetRequiredKeyedService<T>(typeof(TContext))`. The unkeyed `IIntegrationEventOutbox` and `IIdempotencyStore`
resolve to the only registered context, or to the context chosen with `AsDefaultOutbox()` / `AsDefaultInbox()`.
When several contexts register one and none is chosen, resolving
the unkeyed service throws instead of silently binding whichever registered first. Register an
`IIntegrationEventSerializer` globally or keyed by context.
`IIntegrationEventSerializer.SerializePayload` returns the payload with its `EventPayloadEncoding` and content type;
its default implementation wraps `Serialize` as `application/json`. A serializer for another format, such as the
Protobuf serializer in `SharedKernel.Messaging.Protobuf`, overrides it, and the outbox records what it reports.
The generator emits that override for mapped Protobuf messages, which need no `JsonTypeInfo<T>`; see the
`SharedKernel.Messaging.Protobuf` README.

Transport producers register only context-keyed `IEventEnvelopePublisher` instances. Relays prefer their
context-keyed publisher and otherwise require an unkeyed application publisher. Transport consumers
always require the unkeyed application dispatcher; they must never dispatch back through a producer.
Neither path borrows another context's keyed publisher. Configure application event handlers and
business destinations in the consuming application.

A handler exception counts as a failed delivery attempt. When a handler throws because its consumer is in a known,
temporary state, such as a projection under recovery, register that exception with the consumer option
`DeferConsumeWhen`: the message is retried later with backoff without using an attempt, so it is not poisoned.
Ordinary failures must keep counting. The EF Core package README describes the rule, its backoff and its logging.

A transport consumer registers only through `WithPostgreSqlTransportConsumer`, and only
`WithHostedConsumer` starts its background delivery.
