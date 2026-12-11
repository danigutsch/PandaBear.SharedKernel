# ADR-033: Messaging event abstractions and the CloudEvents boundary

**Status**: Accepted - 2026-07-19. Absorbs ADR-024, CloudEvents as an integration-event adapter (2026-06-21). Amended
2026-12-11: the EF Core outbox and transport rows hold an `EventEnvelope` instead of deriving from it, as decided here.

## Context

Cross-process events need stable identity, source, type, subject, timestamp, content type, and schema metadata. The EF Core outbox
persists durable records that hold that metadata, a serialized payload, and runtime state, and later work adds inbound records,
publishers, and transports. The repository needs one place for envelope concepts and a clear line between facts, envelopes,
messages, and persistence rows. The [Messaging README](../../src/SharedKernel/SharedKernel.Messaging/README.md#terms) defines the
terms.

## Decision

- `SharedKernel.Messaging` is the storage-neutral home of `EventEnvelope` and the message concepts that no single event family owns.
  Typed contracts stay in their own modules: domain events in `SharedKernel.Domain`, typed cross-boundary contracts and handlers in
  `SharedKernel.Messaging.IntegrationEvents`, and event streams in `SharedKernel.EventSourcing`.
- CloudEvents is the interoperability envelope. Mapping a typed integration event to CloudEvents attributes is explicit code in
  the adapter package `SharedKernel.Messaging.IntegrationEvents.CloudEvents`, which needs no SDK. The CloudEvents SDK is referenced
  only by an adapter that needs it for a wire format, such as `SharedKernel.Messaging.Protobuf`; no contract package references it,
  and a domain event never becomes a CloudEvent implicitly. `SharedKernel.Messaging.CloudEvents` is reserved for a neutral
  `EventEnvelope` adapter, created only when a concrete use case needs one.
- Durable records compose the envelope with their own state: an outbox message has an envelope plus publish state, and an inbox
  message has an envelope plus processing state. Provider packages such as
  `SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore` own those rows; they are storage records, not public contracts.
  The EF Core rows store the envelope fields in their own columns and expose them as one `Envelope`. They do not map it as an
  EF Core complex type: EF Core 11's in-memory provider, which consumers' tests use, fails to query complex types, and `FromSql`,
  which the atomic PostgreSQL claims use, ignores configured complex column names and expects the prefixed default names.
- Source generation is not used for the row shape: generators handle mechanical mapping, diagnostics, and serializer registration,
  as [generated messaging dispatch ownership](20260719-generated-messaging-dispatch-ownership.md) decides, and not persistence state.

## Rejected alternatives

- A custom envelope format instead of the CloudEvents attributes, where the standard already supplies the interoperability metadata.
- The CloudEvents SDK in the neutral contract packages: it would leak envelope concerns into every caller.
- Transport envelopes for domain events: local facts and cross-process messages have different lifecycles.
- An inheritance hierarchy for the shared envelope fields. It couples unrelated storage records to the public `EventEnvelope`
  type, lets a row stand in wherever an envelope is expected, and needs an EF inheritance mapping (table per hierarchy, per type,
  or per concrete type) as soon as the base is mapped. A base type, if one is ever introduced, stays an internal implementation
  detail and does not replace the envelope concept.
- A `SharedKernel.Events` namespace: `Events` can mean domain, integration, event-sourced, or CloudEvents events here.

## Consequences

- Integration-event contracts stay typed and dependency-light; interoperability mapping is explicit adapter code.
- Outbox and inbox records can share envelope validation without sharing persistence state.
- A relay or consumer passes the row's envelope to `IEventEnvelopePublisher`, so a publisher receives an `EventEnvelope` and
  never a storage row.
- There is one more package, `SharedKernel.Messaging`, between the contracts and the providers.

[Decision index](../README.md); [CloudEvents specification](https://github.com/cloudevents/spec/blob/main/cloudevents/spec.md).
