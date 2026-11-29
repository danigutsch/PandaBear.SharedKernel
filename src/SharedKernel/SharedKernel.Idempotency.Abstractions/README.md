# PandaBear.SharedKernel.Idempotency.Abstractions

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Storage-neutral idempotency primitives for request replay protection, message inbox processing, and projection
deduplication.

The separate EntityFrameworkCore package supplies reusable persistence; applications own its configuration and transactions.

## Concepts

- `IdempotencyScope`: a stable namespace for keys, such as a handler, endpoint, inbox, or projection.
- `IdempotencyKey`: a caller- or message-provided opaque token that is unique inside a scope. Values must be 1
  to 255 characters and can contain only letters, digits, `.`, `_`, `:`, or `-`. Use UUIDv4, UUIDv7, ULID, or
  similarly high-entropy random values; do not include personal data or business identifiers.
- `IdempotencyOperation`: the pair of scope and key used by stores.
- `IIdempotencyStore`: storage-neutral contract for starting, completing, and reading idempotent operations. The
  `TryStart` overload that takes a `retentionOwner` records an opaque owner key (ASCII letters, digits, `.`, `_`, `:`,
  `-`; at most 128 characters) on the entry and `IdempotencyEntry.RetentionOwner` returns it. A store that predates
  the overload keeps working: the default implementation accepts `null` and throws `NotSupportedException` for an owner.
- `IIdempotencyRetentionStore`: optional contract for purging one bounded batch of expired entries. The caller passes a
  cutoff, an optional owner-tracked scope prefix and the held owner keys, and gets purged, held and unattributed
  counts. An expired entry whose owner is held is never deleted. Inside an owner-tracked scope an expired entry
  without an owner is retained and counted as unattributed (fail-closed); outside it entries purge as before. An optional `scopePrefix` limits the purge, and its counts, to the scopes that
  start with it, so a host that shares the table between features can protect the entries of the others; without it
  the purge covers the whole table, and an empty prefix is rejected. An overload that takes a `guard` function lets the
  host veto owners after the store selected the batch and before it deletes: the guard is called once per batch with the
  distinct non-null owners of the selected rows and returns the owners to keep; if it throws, nothing is deleted.
  `PurgeExpiredThrough` includes entries whose last touch equals the cutoff, for selection and counts. It supports the
  same scope, retention and optional guard rules. An older implementation reports `NotSupportedException` for this
  operation. Both `PurgeExpired` overloads continue to use a strict cutoff.
  `PurgeExpiredReporting` (strict cutoff) and `PurgeExpiredThroughReporting` (inclusive cutoff) purge by the same rules and
  also name what they deleted: they pass the deleted entries, as `IdempotencyPurgedEntry` values with the stored scope, key,
  start and completion times and retention owner, to a caller-supplied `report` delegate. The store calls it once per batch,
  after the delete and inside the purge transaction, with at most `batchSize` entries in selection order, and not at all
  when the batch deleted nothing. A host that writes restore-replay history in `report` commits it with the delete or
  loses it with a rollback; if `report` throws, the delete does not commit. The counting overloads are unchanged, and an
  older implementation reports `NotSupportedException` for the reporting ones.

Inbox/outbox tables and projection checkpoints can use these primitives without depending on HTTP, messaging, or a
specific database provider.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Idempotency.Abstractions`. C# namespace: `SharedKernel.Idempotency`. Assembly/project identity: `SharedKernel.Idempotency.Abstractions`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Ownership boundary

This package defines validated operation identity and the persistence contract: keys, scopes,
operations, entries, lifecycle state, and start results. Validation enforces those value contracts.
Retention periods, which scopes are owner-tracked, the held owner keys and purge evidence stay in the host.
It does not execute commands, fingerprint payloads, schedule retries, or choose transaction policy.

`PandaBear.SharedKernel.Idempotency.EntityFrameworkCore` implements persistence separately.
`PandaBear.SharedKernel.HttpClients` owns explicit client retry state. Applications own request
fingerprinting, authorization binding, transaction boundaries, and replay interpretation.

## Preview migration

The package ID replaces `PandaBear.SharedKernel.Idempotency`. Update direct package references and
lock files together. The `SharedKernel.Idempotency` namespace remains unchanged. The project and assembly are now
`SharedKernel.Idempotency.Abstractions`. Request fingerprint helpers have moved to the consuming application; preserve
its existing framing when migrating persisted records. Do not install both package identities.
