# PandaBear.SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Entity Framework Core outbox and inbox persistence provider for typed integration-event messaging.

## Usage

Register every component through the fluent builder of the owning EF Core context,
`services.AddIntegrationEvents<TContext>()`, and its `With*` calls: `WithStorage` (schemas, table names and migration
ownership through `IntegrationEventStorageOptions`), `WithOutbox`, `WithOutboxStorage`, `WithTransportStorage`,
`WithInbox`, `WithPostgreSqlInboxDuplicates`, `WithOutboxRelay`, `WithPostgreSqlOutboxRelay`,
`WithPostgreSqlTransportProducer`, `WithPostgreSqlTransportConsumer` and `WithHostedConsumer`. `AsDefaultOutbox` and
`AsDefaultInbox` choose the unkeyed services when several contexts share a host. The package includes durable outbox
storage, claiming, relay, and PostgreSQL transport components. Producers and consumers register separately.
Applications retain schemas, migrations, transport composition, handler business rules, and retention policy.

### Outbox relay

`WithPostgreSqlOutboxRelay(configure)` registers the context's relay with PostgreSQL `FOR UPDATE SKIP LOCKED` claims
and hosts it; `WithOutboxRelay(configure)` uses provider-neutral claims that rely on concurrency tokens. Both take
`IntegrationEventOutboxRelayOptions`:

- `LastPublishError` stores only the publisher exception type by default, because exception messages can carry payload
  or personal data. Set `StorePublishExceptionMessage = true` to store the bounded exception message instead. The
  option applies to future failures for the configured context; applications govern access to the field and retention
  of existing records.
- The relay retries a failed publication without limit, with a delay that grows to five minutes. Each failed attempt is logged at
  warning level with event id 2104 (`MessagePublishFailed`), the context name, the message id, the attempt number and the
  exception type; the exception itself is attached only with `StorePublishExceptionMessage = true`. Alert on that event or on the retries that `IntegrationEventMessagingHealth.ReadOutbox` reports; the polling telemetry
  counts failed attempts as processed items, because a drain continues past them.
- The hosted relay stays idle while the process generates OpenAPI documents, detected as `OpenApiGenerationMode` in
  `PandaBear.SharedKernel.OpenApi` does: the build-time document generator running in the `OpenApiGeneration` host
  environment. Set `PublishInBackground = false` for
  a host that registers the relay, for example to run migrations or to publish on demand, but leaves background
  publication to another process.

```csharp
services.AddIntegrationEvents<AppDbContext>()
    .WithOutbox()
    .WithPostgreSqlOutboxRelay(options => options.PublishInBackground = runsBackgroundServices);
```

Transport consumers retry a failing message without limit unless `IntegrationEventOutboxRelayOptions.MaxConsumeAttempts` is set. When a message reaches that limit it is poisoned: it stops being claimed, so later messages for the same consumer keep flowing. Use `IntegrationEventTransportPoison.CountPoisoned` to alert on poisoned messages and `IntegrationEventTransportPoison.ReleasePoisoned` to return one to delivery with a fresh attempt budget after the cause is fixed. Release from an audited operator workflow; the package does not record who released a message. Adding the poison column and index requires a migration in the context that owns the transport table. `LastConsumeError` holds only the exception type name, never its message, because messages can embed payload or personal data. Each failed attempt is logged through `ILogger` with the exception, consumer name, message id and attempt number; poisoning logs at error level. Read the exception text from logs, not the table.

### Deferring a message without using an attempt

A consumer can be in a known, temporary state in which it must not handle messages yet and must not lose them,
such as a projection that an operator is recovering. Set `IntegrationEventOutboxRelayOptions.DeferConsumeWhen` to a
rule that returns `true` for the exception the handler throws in that state:

```csharp
services.AddIntegrationEvents<ConsumerDbContext>()
    .WithPostgreSqlTransportConsumer(
        "destination",
        options =>
        {
            options.MaxConsumeAttempts = 10;
            options.DeferConsumeWhen = static exception => exception is ProjectionRecoveringException;
        })
    .WithHostedConsumer();
```

When the rule matches, the consumer releases the message for a later retry without counting an attempt, so a
deferred message is never poisoned, whatever the attempt limit. Its attempt count and `LastConsumeError` stay as they
were. To avoid a busy loop, each deferral waits twice as long as the message waited before, starting at one second
and capped at five minutes, the same cap as failed attempts. Later messages for the consumer keep flowing while one is
deferred. Each deferral is logged at information level with event id 2103 (`MessageHandlingDeferred`), the consumer
name, message id, attempt count, exception type and next attempt time. The exception itself is not attached, so its
message, which can carry payload data, is not logged. The rule runs inside the consumer's batch, so it must not throw;
an exception from the rule ends the batch.

Use a deferral only for a state that the consumer will leave on its own or through a planned operator action, and
match only the exception that reports that state. An ordinary failure, such as a bug, invalid data or an unavailable
dependency, must not match: it has to keep counting toward `MaxConsumeAttempts` so that it is poisoned and an operator
sees it. A message that stays deferred is retried every five minutes until the state ends.

Deferral needs no schema change. Delivery inspection lists a deferred message as pending, with its next attempt time.
`IntegrationEventMessagingHealth.ReadTransport` does not count a deferral as a retry: only a message that has also
failed at least once is counted there.

`IntegrationEventMessagingHealth.ReadOutbox` reports unpublished messages and publication retries.
`ReadTransport` reports terminal failures and delivery retries for one selected consumer. Each
method reads counts and oldest timestamps together from the supplied context's table mappings.
Retries with timestamps at or before the specified cutoff are due, including ones with an active
lease. The results contain counts and timestamps. Applications derive ages and evaluate their own
threshold policies.

A separate query context can map the writer's outbox table with
`AddIntegrationEvents<TContext>().WithOutboxStorage()`. Set its schema and table name to match the
writer through `WithStorage` and set `ExcludeOutboxFromMigrations` on the query context. The mapping leaves writer and relay
registration with the owning context.

Outbox and transport rows store the envelope fields in their own columns, such as `EventId` and
`Payload`, and are not `EventEnvelope` instances. The relay and the transport consumer pass a
new `EventEnvelope` built from those columns to `IEventEnvelopePublisher`, never the row. Code
that reads rows through EF Core metadata reads the envelope fields as properties of the row.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version. The code requires the package's target runtime; integration examples assume application-owned host/provider configuration.

```text
dotnet add package PandaBear.SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore --version <validated-candidate-version> --source <private-candidate-feed>
```

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

public static class Example
{
    public static IServiceCollection RegisterProducer(IServiceCollection services)
    {
        services.AddIntegrationEvents<AppDbContext>()
            .WithOutbox()
            .WithPostgreSqlOutboxRelay();

        return services;
    }
}

public sealed class AppDbContext : DbContext;
```

## Delivery inspection

Use `IntegrationEventDeliveryInspection.ReadOutbox` with the outbox storage mapping and
`ReadTransport` with the transport storage mapping and an exact consumer name. The queries
return pending rows and include inbound terminal failures. You can filter by exact event ID,
event type, workflow correlation ID, or an inclusive UTC storage-time cutoff. Pages hold up to
100 rows and are ordered by timestamp and storage identifier. Pass the returned cursor with
the same scope and filters to continue. The storage can change between queries as normal
delivery completes.

Use `ReadMatchingOutbox` or `ReadMatchingTransport` to restrict a page to event identifiers
from a durable application relationship. Supply a query from the same EF Core context that
selects the exact stored envelope identifier strings. The provider applies that query and
the delivery filters in one statement before paging. Keep the same identifier query when
continuing a page. The reader's database principal needs permission to read the selected
application metadata as well as the delivery metadata.

Use `IntegrationEventDeliveryInspection.ReadRetainedOutbox` with the same outbox mapping for
an exact event ID lookup, including after successful publication. The result includes the
publication time, failed attempt count, retry timestamps and the stored workflow correlation
ID. An absent or purged row returns no result. The lookup uses the existing unique event ID
index. A reader limited by column grants also needs `SELECT` on the `WorkflowCorrelationId`
column.

Pages contain delivery metadata only. Keep raw payloads, extension attributes and error details
outside the operator projection. The application controls access to event identifiers and any
workflow that claims, replays, exports or removes a message.

### Workflow correlation

Use the `IIntegrationEventOutbox.Enqueue(integrationEvent, workflowCorrelationId, ct)`
overload to associate a nonempty application-chosen GUID with an event. The EF outbox writes the
ID independently of payload serialization. The relay carries it in the `workflowid` envelope
extension as a GUID string in D format. The PostgreSQL transport records the typed ID with
the received envelope. Missing, malformed or repeated reserved values leave the typed ID
absent. The enqueue overload without a workflow ID leaves the ID absent.

Set `IntegrationEventDeliveryFilter.WorkflowCorrelationId` to read matching pending rows
through the same bounded inspection API. Its delivery and consumer predicates apply as well.
Choose and authorize workflow identities in the application independently of event identity,
causation and tracing. A received ID alone establishes no domain ownership.

The workflow ID is a nullable, indexed column of each outbox and transport table. Apply the
owning contexts' migrations for it before deploying readers or publishers that use it; rows
written without it have no workflow ID. Enable correlated enqueue once the participating
transports can store the typed ID. A transport without the column preserves the extension
without populating the query column.

## Payload reads and operator controls

Use `IntegrationEventPayloadReader.ReadOutbox` with the outbox mapping and an exact event ID, or
`ReadTransport` with the transport mapping, an exact consumer name and an exact event ID. Pass
the largest payload length the caller accepts. Each read runs one statement. The database
compares the stored length with the bound and returns the body only when it fits, so an
oversized body is not transferred. The length counts characters as the database string length
function does; PostgreSQL counts Unicode code points. The result has a `Status` of `Found`,
`TooLarge` or `NotFound`. `Metadata` holds the storage ID, event ID and type, workflow
correlation ID, recorded time, content type, payload encoding and stored length, separately
from `Payload`. A retained outbox row is readable before and after publication. A transport
row is readable until it is processed, including when it is poisoned. Absent, purged and
processed rows return `NotFound`. The reader does not select extension attributes, subjects,
claim owners or stored error text.

Use `IntegrationEventOutboxControl.ScheduleRepublish` to publish an outbox message again under
the same event ID and storage row. A published row is terminal: it returns to pending
publication at the requested time with a fresh attempt count. An unclaimed pending row,
including a scheduled retry, moves its next attempt and keeps its attempt history. A row that
a relay has claimed reports `Claimed` and is not changed. Repeating the call with the same time
reports `AlreadyScheduled` and writes nothing. Consumers receive the republished event with the
same ID. When the context also maps transport storage and still holds a delivery for the event,
a published row reports `DeliveryRetained` and is not changed: the PostgreSQL transport
producer would add a second delivery that the unique consumer and event index rejects, and the
relay save would fail. Purge the poisoned delivery first, or use `ReleasePoisoned` to retry it.
The check reads the transport table by event ID across consumers.

Use `IntegrationEventOutboxControl.PurgePublished` to delete a published outbox row and
`IntegrationEventTransportPoison.PurgePoisoned` to delete one consumer's poisoned transport row.
These are the only terminal states. Other rows report `NotTerminal` and are not changed, and a
repeated purge reports `NotFound`. A purge of one consumer's row leaves the same event for other
consumers.

The republish and purge calls load the row through the supplied context and save it, so a
change the application tracks on the same context, such as an audit record, commits with them.
A relay that claims the row between the read and the save makes the save fail with
`DbUpdateConcurrencyException`. Applications own authorization, audit, confirmation and the
serialization of concurrent operator requests for the same message.

## Completed inbox duplicates

For an owned PostgreSQL inbox, add
`WithPostgreSqlInboxDuplicates(consumerName, inboxScopePrefix)` to the context's builder
alongside `WithInbox`. Apply the context's migration before deploying a
caller. The opt-in model adds a separate observation table in the inbox schema. Pass a distinct
table name when multiple owners share a schema. The foreign key to the inbox entry applies the
entry's retention decision to its observation, including any retained ownership hold.

Resolve the scoped `IntegrationEventInboxDuplicateRecorder<TContext>` and call `Record` when
handling was skipped because the inbox operation is complete. Supply the exact inbox scope,
typed event ID and observation time. The operation key uses the event GUID in N format. The
recorder matches the scope to the registered consumer using an ordinal prefix comparison.
Keep bindings stable across deployments. Bindings for a context use one table and cannot
overlap. The write confirms that the entry is completed, increments the counter atomically up
to the maximum signed 32-bit value and keeps the latest observation time. An unregistered
scope, a missing or in-progress entry, or a different operation for an already observed
consumer and event produces no observation. The call participates in the current transaction.
Until that transaction ends, it holds a `FOR NO KEY UPDATE` row lock on the completed entry: other
recordings of the same operation and updates of the entry wait, so concurrent recordings of one
operation are all counted. In a `REPEATABLE READ` or `SERIALIZABLE` transaction whose snapshot is older than
another recording of the same event, `Record` fails with a serialization failure (SQLSTATE `40001`), never with a
unique violation; run the transaction again. Only an explicit call to `Record` writes a duplicate observation.

### Running a handler once per event

`WithPostgreSqlInboxDuplicates` also registers the recorder as `IIntegrationEventDuplicateRecorder`.
Register each handler of a consumer with
`services.AddIdempotentIntegrationHandler<TEvent, THandler>(new IdempotentIntegrationEventOptions(inboxScopePrefix, telemetry))`.
The decorator starts an inbox operation per event (scope `inboxScopePrefix` + event type + `.v` + version, key
the event ID in N format) without holding it, so only a completed delivery blocks a later one. A completed
event is skipped and recorded as a duplicate. A failed handler leaves its entry started and the next
delivery runs again. A recording failure only increments `duplicate_observation_failed`; the event is still
skipped. A started entry that a concurrent delivery holds makes the delivery fail, so the inbox retries it.

`IntegrationEventHandlingTelemetry(activitySource, meter, boundedContext)` emits the activity
`sharedkernel.integration_events.handle`, the counters `sharedkernel.integration_events.handled` and
`sharedkernel.integration_events.idempotency.operations`, and the tags `sharedkernel.integration_events.type`, `.version`,
`.outcome`, `.idempotency.outcome` and `.bounded_context`; failures also set `error.type`. The bounded context is a tag value, so
contexts share the names.

Use `ReadPage` and `ReadHealth` on an opted-in context with the exact consumer name. A page
contains event IDs, counts and latest observation times, with an optional exact event filter
and a maximum of 100 rows. The `ReadPage` overload with `observedSince` includes only rows
whose latest observation falls at or after that instant. Pass the same consumer and filters
when continuing. Observation times can advance between reads. Health returns counts for all
retained observations. Application authorization, migration, and retention policy apply to
both read and write use.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore`. C# namespace: `SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore`. Assembly/project identity: `SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
