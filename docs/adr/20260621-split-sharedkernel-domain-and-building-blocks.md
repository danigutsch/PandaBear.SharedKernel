# ADR-022: Separate domain primitives and building blocks

Status: accepted — 2026-06-21. Amended 2026-11-25: `IIdentified<TId>` and `ValueObject` moved to `SharedKernel.Domain`.

## Context

Aggregate contracts, domain events, identity interfaces, and value objects have different consumers. A catch-all shared package forces
every consumer to take dependencies it does not need and hides which package owns a concept.

## Decision

`SharedKernel.Domain` has no package dependency. It owns the aggregate-root contracts, `IDomainEvent`, typed in-process domain-event
dispatch, and the base modeling contracts: `IEntity<TId>`, `IIdentified<TId>`, and `ValueObject`. `SharedKernel.BuildingBlocks` owns the
reusable value objects built on them and references `SharedKernel.Domain`. Mechanical identity support stays opt-in; generators do not own
business validation.

Until the 2026-11-25 amendment both base contracts lived in `SharedKernel.BuildingBlocks`, which made Domain depend on BuildingBlocks for one
interface.

## Rejected alternatives

- One combined domain and value-object package: the two have different consumers.
- A broad shared project: ownership becomes unclear.

## Cost

- Two packages where one would do for a consumer that needs both.
- The amendment moved two public types to another namespace, a breaking change for consumers.

[Decision index](../README.md); [type placement](../package-development.md#type-placement).
