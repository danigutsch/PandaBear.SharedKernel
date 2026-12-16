# PandaBear.SharedKernel.Idempotency.Abstractions

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Storage-neutral idempotency primitives for request replay protection, message inbox processing, and projection
deduplication, and a runner that executes a command once per idempotency key.

The separate EntityFrameworkCore package supplies reusable persistence; applications own its configuration and transactions.

## Concepts

- `IdempotencyScope`: a stable namespace for keys, such as a handler, endpoint, inbox, or projection.
- `IdempotencyKey`: a caller- or message-provided opaque token that is unique inside a scope. Values must be 1
  to 255 characters and can contain only letters, digits, `.`, `_`, `:`, or `-`. Use UUIDv4, UUIDv7, ULID, or
  similarly high-entropy random values; do not include personal data or business identifiers.
- `IdempotencyOperation`: the pair of scope and key used by stores.
- `IIdempotencyStore`: storage-neutral contract for starting, completing, and reading idempotent operations. The
  `TryStart` overload that takes a `retentionOwner` records an opaque owner key (ASCII letters, digits, `.`, `_`, `:`,
  `-`; at most 128 characters) on the entry and `IdempotencyEntry.RetentionOwner` returns it; `null` records no owner.
  `Complete` saves the completion; `StageCompletion` stages it for the caller's own save.
- `IIdempotencyRetentionStore`: contract for purging one bounded batch of expired entries. A store implements every
  purge below. The caller passes a cutoff, an optional owner-tracked scope prefix and the held owner keys, and gets
  purged, held and unattributed counts. An expired entry whose owner is held is never deleted. Inside an owner-tracked
  scope an expired entry without an owner is retained and counted as unattributed (fail-closed); outside it entries
  purge normally. An optional `scopePrefix` limits the purge, and its counts, to the scopes that start with it, so a
  host that shares the table between features can protect the entries of the others; without it the purge covers the
  whole table, and an empty prefix is rejected. An overload that takes a `guard` function lets the host veto owners
  after the store selected the batch and before it deletes: the guard is called once per batch with the distinct
  non-null owners of the selected rows and returns the owners to keep; if it throws, nothing is deleted.
    - `PurgeExpired` uses a strict cutoff: it purges entries last touched before the cutoff.
    - `PurgeExpiredThrough` uses an inclusive cutoff: it also purges entries last touched at the cutoff, with the same
      scope, retention and guard rules.
    - `PurgeExpiredReporting` (strict cutoff) and `PurgeExpiredThroughReporting` (inclusive cutoff) purge by the same
      rules and also name what they deleted: they pass the deleted entries, as `IdempotencyPurgedEntry` values with the
      stored scope, key, start and completion times and retention owner, to a caller-supplied `report` delegate. The
      store calls it once per batch, after the delete and inside the purge transaction, with at most `batchSize` entries
      in selection order, and not at all when the batch deleted nothing. A host that writes restore-replay history in
      `report` commits it with the delete or loses it with a rollback; if `report` throws, the delete does not commit.
    - `Remove(operation, ct)` deletes the entry of one operation whatever its age, state or owner and returns whether a row
      existed, so a host that rolls an operation back lets the same key start again. It consults no holds.

Inbox/outbox tables and projection checkpoints can use these primitives without depending on HTTP, messaging, or a
specific database provider.

## Run a command once per idempotency key

`IdempotentCommandRunner` executes a command that returns `Result<T>` under an `IdempotencyOperation` and replays its
outcome to repeated requests:

```csharp
using SharedKernel.Idempotency;
using SharedKernel.Results;

var runner = new IdempotentCommandRunner(idempotencyStore, TimeProvider.System);
var operation = new IdempotencyOperation(IdempotencyScope.From("payments.record-payment"), key);

Result<Guid> result = await runner.Execute(
    operation,
    requestFingerprint,
    retentionOwner: bookingId.ToString("N"),
    async ct => await RecordPayment(command, ct),
    ct);
```

- The first request claims the operation with `TryStart`, recording the retention owner, runs the command and, when it
  succeeds, completes the entry with `{requestFingerprint}:{value}` as the result fingerprint. The value is written in
  invariant-culture text and parsed back on replay, so `T` implements `IParsable<T>` and `IFormattable`, as `Guid`,
  numbers and dates do.
- A repeated request with the same fingerprint returns the stored value as `Ok` without running the command.
- A request with a different fingerprint returns a `conflict` failure: the key was already used for other inputs.
- While another caller holds the claim, the request returns a `concurrency_conflict` failure; the caller retries later.
  The store's unique claim decides concurrent first use, so the runner takes no locks.
- A failed result or an exception leaves the claim started. When the caller's transaction rolls back the claim goes
  with it; otherwise the key reports `concurrency_conflict` until `ProcessingTimeout` (five minutes by default) passes
  and a retry claims it again.

The request fingerprint is a privacy-safe digest of the inputs that must match for a replay, such as a SHA-256 hex
string; it must not be blank or contain `:`, and the stored result fingerprint must fit the store's column (512
characters for the EF Core store). Let the command stage its changes in the unit of work that the store saves, or run
the runner inside the caller's transaction, so the command's changes and the completion commit together. The runner
throws `ArgumentException` for an operation without a scope or key; validate caller input first, for example with
`IdempotencyKeyHeader.Create` from `PandaBear.SharedKernel.Idempotency.AspNetCore`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Idempotency.Abstractions`. C# namespace: `SharedKernel.Idempotency`. Assembly/project identity: `SharedKernel.Idempotency.Abstractions`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Ownership boundary

This package defines validated operation identity and the persistence contract: keys, scopes,
operations, entries, lifecycle state, and start results. Validation enforces those value contracts.
`IdempotentCommandRunner` claims, completes and replays one operation through that contract.
Retention periods, which scopes are owner-tracked, the held owner keys and purge evidence stay in the host.
It does not fingerprint payloads, schedule retries, or choose transaction policy.

`PandaBear.SharedKernel.Idempotency.EntityFrameworkCore` implements persistence separately.
`PandaBear.SharedKernel.HttpClients` owns explicit client retry state. Applications own request
fingerprinting, authorization binding, and transaction boundaries.
