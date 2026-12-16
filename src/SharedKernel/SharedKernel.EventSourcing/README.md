# SharedKernel.EventSourcing

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Storage-neutral event-sourcing primitives for aggregates, append/load operations, stream versions, and projections.

This project contains the storage-neutral abstractions, the registry-based event serializer and the projection
runner. Reusable provider implementations belong in adapter packages such as `SharedKernel.EventSourcing.Npgsql`;
bounded-context infrastructure owns composition, schema names, migrations, read models, and context-specific
projection rebuild policy.

## Event serializer

`RegisteredEventSerializer` implements `IEventSerializer` from a registry. Each event payload is added with its stable,
versioned type name and the `JsonTypeInfo` of a source-generated context, so serialization needs no reflection and
works with trimming and NativeAOT. A payload with an invariant that JSON deserialization does not enforce passes a
`validateOnRead` check, which throws `JsonException` to reject the stored payload. Registration is by exact type; an
unregistered type or name throws `NotSupportedException`.

```csharp
var serializer = RegisteredEventSerializer.CreateBuilder()
    .Add("orders.placed.v1", OrderEventJsonContext.Default.OrderPlaced)
    .Add("orders.shipped.v1", OrderEventJsonContext.Default.OrderShipped, shipped => Validate(shipped))
    .Build();
```

## Projection runner

`ProjectionRunner` reads each registered `IProjection` one batch of events after its checkpoint, applies them in
position order, and saves the checkpoint. A failure is recorded and rethrown, so the next run resumes from the last
saved checkpoint. `AddProjectionRunner` registers the runner as a scoped service and a `ProjectionHostedService`
that polls it on a `PollingBackgroundService`.

`ProjectionTelemetry` takes the `ActivitySource` and the `Meter` of the host and a bounded-context value. It emits the activity
`sharedkernel.event_sourcing.projection.process`, the counters `sharedkernel.event_sourcing.projection.events` and
`sharedkernel.event_sourcing.projection.batches`, and tags such as `sharedkernel.event_sourcing.projection.name` and
`sharedkernel.event_sourcing.outcome`; the bounded context is a tag value, so contexts share the names.

```csharp
services.AddProjectionRunner(new ProjectionRunnerOptions(
    new ProjectionTelemetry(activitySource, meter, "catalog"),
    "catalog-projections"));
```

## Package identity and availability

Package ID: `PandaBear.SharedKernel.EventSourcing`. C# namespace: `SharedKernel.EventSourcing`. Assembly/project identity: `SharedKernel.EventSourcing`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
