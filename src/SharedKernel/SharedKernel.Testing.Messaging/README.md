# SharedKernel.Testing.Messaging

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Event envelope publisher, integration-event outbox and handler fakes for SharedKernel and application test suites.

## Usage

```csharp
using SharedKernel.Testing.Messaging;

var publisher = new RecordingEventEnvelopePublisher();
await relay.Run(publisher, ct);
publisher.Published.ShouldHaveSingleItem();
```

`RecordingEventEnvelopePublisher` stores published envelopes and can fail every call or only the first. `StaticRecordingEventEnvelopePublisher` records into a static list for publishers the container creates by type. `DisposableEventEnvelopePublisher` and `AsyncDisposableEventEnvelopePublisher` count disposals. `ControlledEventEnvelopePublisher` blocks its first two calls until released. `DelegatingEventEnvelopePublisher` forwards to a wrapped publisher. `CapturingIntegrationEventHandler<TIntegrationEvent>` records the events it handles in a static list per event type.

`CapturingIntegrationEventOutbox` replaces the durable outbox in application tests. It implements
`IIntegrationEventOutbox` and `IDomainEventIntegrationEventOutbox`, records every enqueued event in
`Enqueued` as an `EnqueuedIntegrationEvent` with its workflow correlation identifier, and rejects an empty workflow
identifier and a cancelled token as the durable outbox does. Set `OnEnqueue` to observe each event as it is enqueued,
for example to note how many changes a unit of work had saved at that moment.

```csharp
var outbox = new CapturingIntegrationEventOutbox();
services.AddSingleton<IIntegrationEventOutbox>(outbox);

await handler.Handle(command, ct);

var enqueued = outbox.Enqueued.ShouldHaveSingleItem();
enqueued.IntegrationEvent.ShouldBeOfType<TourOpened>();
```

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Testing.Messaging`. C# namespace: `SharedKernel.Testing.Messaging`. Assembly/project identity: `SharedKernel.Testing.Messaging`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
