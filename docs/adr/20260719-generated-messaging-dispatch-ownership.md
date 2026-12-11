# ADR-039: Generated Messaging Dispatch Ownership

**Status**: Accepted - 2026-07-19

## Context

Domain events describe facts inside an aggregate boundary; integration events are explicit, versioned contracts that cross a
process or module boundary. Their public APIs stay distinct, and a domain event never publishes an integration event
implicitly: a generated mapping names each pair.

The mediator, domain-event, and integration-event stacks accumulated adapters, registration objects,
dictionaries, and service-provider lookup after closed generic types had already been known at compile
time. That duplicated dispatch ownership and made composition order determine which
`IDomainEventDispatcher` implementation won.

A bounded comparison of Mediator 3.0.2, Immediate.Handlers 3.11.1, Foundatio.Mediator 1.3.3, and
FastEndpoints showed that direct generated methods and exhaustive cases keep consumer glue smaller and
more explicit than runtime type recovery. The research supports generation of mechanical binding, not
adoption of another mediator framework or generation of business logic.

## Decision

- The mediator generator emits typed request, stream, notification, handler, and pipeline paths.
  Generic sender and publisher APIs remain for real interface-typed and object-dispatch callers, and
  forward through exhaustive generated cases.
- `AppMediator` receives closed typed `Func<T>` handler and pipeline dependencies. The factories defer
  scoped resolution until dispatch, avoiding constructor cycles without a general runtime registry.
- Domain-event provider generators emit closed `IDomainEventDispatchHandler` implementations. The
  scoped `CompositeDomainEventDispatcher` composes outbox and audit handlers without registration-order
  ownership of `IDomainEventDispatcher`. These APIs belong to `SharedKernel.Domain`; the EF integration
  belongs to `SharedKernel.Domain.EntityFrameworkCore`.
- Each host supplies explicit `JsonTypeInfo<T>` metadata. Generated serializers and envelope publishers
  use closed typed cases instead of contract registration objects or dictionaries.
- Background consumers retain the genuine scope boundaries. One consumer scope owns each claimed
  batch and its generated publisher. Each envelope delivery creates and asynchronously disposes a child
  scope, then resolves the closed `IIntegrationEventHandler<T>` from that scope. The transport consumer
  passes the batch's messages to the publisher sequentially and forwards cancellation without
  generating business logic.
- Outbox and inbox registration remain separate. Producer contexts do not acquire inbox schema or
  idempotency services implicitly.

### Contract ownership

Domain dispatch contracts live in the `SharedKernel.Domain` namespace, with EF integration in `SharedKernel.Domain.EntityFrameworkCore`. The corresponding package IDs are `PandaBear.SharedKernel.Domain` and `PandaBear.SharedKernel.Domain.EntityFrameworkCore`; namespaces and package identities are distinct. Superseded dispatch adapters are not retained through forwarding packages or compatibility namespaces. Review deliberate source breaks using the existing API gates and [namespace decision](20261124-sharedkernel-namespaces.md).

## Rejected alternatives

- Runtime registries, registration objects, dictionaries and dispatch-time `IServiceProvider` lookup, as MediatR-style
  dispatchers and the earlier separate domain- and integration-event adapters used. They recover at run time what the
  compiler already knows, and composition order decided which dispatcher won.
- Adopting Mediator, Immediate.Handlers, Foundatio.Mediator or FastEndpoints. The comparison supported generating the
  mechanical binding, not taking another framework's runtime model and dependency.
- One generic notification contract for every event, and automatic conversion of domain events to integration events.
  The first hides the lifecycle differences between local facts and external contracts; the second lets internal facts
  define external contracts.

## Consequences

- Missing and duplicate integration-event consumer handlers fail compilation with `SKMSG001` and
  `SKMSG002`; duplicate consumer event types, in either payload format, fail compilation with
  `SKMSG003`; invalid registered contract types fail compilation with `SKMSG006`.
- Protobuf messages (`Google.Protobuf.IMessage`) need no JSON metadata: the generated serializer writes
  mapped ones as base64 with `application/protobuf`, and the generated publisher delivers consumers
  registered with `AddProtobufIntegrationEventConsumer` from a Base64 `application/protobuf` envelope.
- The generated publisher constructor holds the scope factory and closed JSON metadata for JSON
  consumers, not scoped handlers. Closed handler registrations remain visible to DI validation and are resolved only inside
  an envelope's asynchronously disposed child scope.
- Adding a contract requires explicit metadata and generated host composition.
- Dynamic runtime registries are not retained without a demonstrated dynamic caller.
- The generators are owned here: their bugs, diagnostics and compatibility with each Roslyn version are this
  repository's cost.
- Generated delivery resolves the closed `IIntegrationEventHandler<T>` interface, not the concrete handler, because
  consumers compose idempotency as a decorator of that interface. Its one `GetRequiredService` site is bounded to an
  envelope's child scope; ordinary mediator dispatch has none.

[Decision index](../README.md).


Reviewed for the standalone library: 2026-10-20. Namespaces above and project/assembly identities use `SharedKernel.*`; package IDs remain `PandaBear.SharedKernel.*`.
