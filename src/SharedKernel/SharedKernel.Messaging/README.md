# SharedKernel.Messaging

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Storage-neutral messaging primitives for event envelopes and message metadata.

This package owns concepts that are not specific to domain events, typed integration events, event
sourcing, or one transport provider.

## Usage

Use `EventEnvelope` for storage-neutral metadata and encoded payloads. It is sealed and immutable: build one with its validating constructor, and compose it in a storage row rather than deriving from it. Implement `IEventEnvelopePublisher.Publish` at the transport boundary and propagate its cancellation token. Typed integration contracts and provider persistence belong in their respective integration-event modules.

## Terms

Use `Event` for facts and contracts, `Message` for delivery records, and `Envelope` for metadata and serialized data; do not use
one class as all three.

| Term | Meaning | Owns persistence? |
| --- | --- | --- |
| `DomainEvent` | Business fact raised by an aggregate inside one bounded context. | No |
| `IntegrationEvent` | Versioned cross-boundary event contract. | No |
| `EventEnvelope` | Serialized event identity, type, time, source, content type, payload, and metadata. | No |
| `Message` | Delivery or processing unit that carries an envelope through a runtime boundary. | No |
| `OutboxMessage` | Durable outbound message with envelope plus publish state. | Yes |
| `InboxMessage` | Durable inbound message with envelope plus processing or de-duplication state. | Yes |
| `IdempotencyEntry` | Generic operation ledger keyed by scope and key. Can back inbox behavior. | Yes |
| `CloudEvent` | Standards-based event envelope at an interoperability boundary. | No |

The [messaging decision](../../../docs/adr/20260705-messaging-event-abstractions.md) records which package owns each concept and
where CloudEvents mapping lives.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Messaging`. C# namespace: `SharedKernel.Messaging`. Assembly/project identity: `SharedKernel.Messaging`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
