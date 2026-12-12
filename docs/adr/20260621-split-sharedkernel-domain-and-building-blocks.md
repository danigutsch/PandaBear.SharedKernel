# ADR-022: Separate domain primitives and building blocks

Status: accepted — 2026-06-21.

## Context

Aggregate contracts, domain events, identity interfaces, and value objects have different consumers. A catch-all shared package forces
every consumer to take dependencies it does not need and hides which package owns a concept.

## Decision

`SharedKernel.Domain` has no package dependency. It owns the aggregate-root contracts, `IDomainEvent`, typed in-process domain-event
dispatch, and the base modeling contracts: `IEntity<TId>`, `IIdentified<TId>`, and `ValueObject`. `SharedKernel.BuildingBlocks` owns the
reusable value objects built on them and references `SharedKernel.Domain`. Mechanical identity support stays opt-in; generators do not own
business validation. Because the base contracts live in `SharedKernel.Domain`, Domain depends on no other SharedKernel package.

## Rejected alternatives

- One combined domain and value-object package: the two have different consumers.
- A broad shared project: ownership becomes unclear.
- The base modeling contracts in `SharedKernel.BuildingBlocks`: Domain would depend on BuildingBlocks for one interface.

## Cost

- Two packages where one would do for a consumer that needs both.

[Decision index](../README.md); [type placement](../package-development.md#type-placement).
