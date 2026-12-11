# ADR-027: PostgreSQL primitives without a neutral abstraction

Status: accepted — 2026-06-24.

## Context

Neutral capability packages and provider adapters are split as [package development](../package-development.md#provider-packages)
describes. Some PostgreSQL mechanics, such as advisory locks, have no counterpart that a neutral contract could describe without
inventing semantics the other providers lack.

## Decision

`SharedKernel.Npgsql` exposes inherently PostgreSQL-specific primitives directly, without a neutral abstraction. Transaction and session
advisory locks run parameterized PostgreSQL operations on caller-supplied connections, transactions, or data sources. The caller keeps the
transaction or lease for the whole critical section, and disposal releases session ownership. The
[Npgsql README](../../src/SharedKernel/SharedKernel.Npgsql/README.md#contract) states the contract and what callers own.

## Rejected alternative

A neutral distributed-lock abstraction with a PostgreSQL provider. No second provider exists, and the abstraction would have to hide
transaction-scoped locks, session leases, and lock ordering, which are the properties callers rely on.

## Cost

- Callers bind to PostgreSQL. A second database needs its own primitives, and code that uses them changes.
- Factoring the provider code must not weaken the lock guarantees that the tests prove.

[Decision index](../README.md).
