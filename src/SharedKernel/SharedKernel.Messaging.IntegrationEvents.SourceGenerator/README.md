# PandaBear.SharedKernel.Messaging.IntegrationEvents.SourceGenerator

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Source generator for typed domain-event to integration-event messaging mappings.

## Usage

Reference this package as a compiler analyzer with the domain and integration-event contracts. Declare `IntegrationEventMappingAttribute` mappings and explicit consumer metadata/handlers. The generator emits typed domain-to-integration mappings and closed dispatch paths; it reports missing or duplicate consumer registrations at compilation. Applications own payload contracts, business handlers, JSON metadata, and host scopes.

An assembly may both produce and consume: the generated serializer covers every registered contract, while the generated envelope publisher takes JSON metadata only for consumed contracts. The handler for each consumed contract must be declared in the same assembly as its `AddIntegrationEventConsumer` registration (`SKMSG001`); a thin handler that delegates to application code in another assembly satisfies this.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version. The code requires the package's target runtime; integration examples assume application-owned host/provider configuration.

```text
dotnet add package PandaBear.SharedKernel.Messaging.IntegrationEvents.SourceGenerator --version <validated-candidate-version> --source <private-candidate-feed>
```

Compiler assets are delivered as analyzers. Add the matching runtime contracts explicitly; the runtime package does not bundle this generator. Keep the generator as a development-only reference (`PrivateAssets="all"`) and use a compiler compatible with the documented Roslyn 5.9 baseline.

```csharp
using SharedKernel.Domain;
using SharedKernel.Messaging.IntegrationEvents;

public sealed record ItemCreated(Guid Id, DateTimeOffset Time) : IDomainEvent;
public sealed record ItemPublished(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
{
    public static string EventType => "example.item.published";
    public static int EventVersion => 1;
}

public static class ItemMappings
{
    [IntegrationEventMapping]
    public static ItemPublished Map(ItemCreated item, Guid eventId, DateTimeOffset occurredAt)
        => new(eventId, occurredAt);
}
```

## Diagnostics

| ID | Default severity | Purpose |
| --- | --- | --- |
| `SKMSG001` | Error | Integration-event consumer handler is missing. |
| `SKMSG002` | Error | Integration-event consumer has multiple handlers. |
| `SKMSG003` | Error | Integration-event consumers declare the same event type. |
| `SKMSG004` | Error | Integration-event mapping method is invalid. |
| `SKMSG005` | Error | Integration-event mapping pair is ambiguous. |
| `SKMSG006` | Error | Registered integration-event contract is invalid. |

### SKMSG001

Integration-event consumer handler is missing.

Message: `Integration-event consumer '{0}' must have one concrete IIntegrationEventHandler<T> implementation`

### SKMSG002

Integration-event consumer has multiple handlers.

Message: `Integration-event consumer '{0}' has {1} concrete IIntegrationEventHandler<T> implementations`

### SKMSG003

Integration-event consumers declare the same event type.

Message: `Integration-event consumers '{0}' declare duplicate event type '{1}'`

### SKMSG004

Integration-event mapping method is invalid.

Message: `Method '{0}' marked with IntegrationEventMappingAttribute must be a non-generic static accessible method on accessible non-generic containing types with signature TIntegrationEvent Method(TDomainEvent, Guid, DateTimeOffset); TDomainEvent and TIntegrationEvent must be concrete, closed, accessible classes or structs`

### SKMSG005

Integration-event mapping pair is ambiguous.

Message: `Domain event '{0}' has {2} mappings to integration event '{1}': {3}`

### SKMSG006

Registered integration-event contract is invalid.

Message: `Registered integration-event contract '{0}' must be a concrete, closed class or struct accessible to generated code; a Protobuf consumer must also implement Google.Protobuf.IMessage and have a public parameterless constructor`

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Messaging.IntegrationEvents.SourceGenerator`. C# namespace: `SharedKernel.Messaging.IntegrationEvents.SourceGenerator`. Assembly/project identity: `SharedKernel.Messaging.IntegrationEvents.SourceGenerator`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
