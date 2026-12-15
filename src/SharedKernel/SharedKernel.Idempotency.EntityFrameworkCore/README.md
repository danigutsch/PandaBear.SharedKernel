# PandaBear.SharedKernel.Idempotency.EntityFrameworkCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Entity Framework Core persistence provider for reusable idempotency stores.

## Usage

Register `AddIdempotencyStore<TContext>()` with the owning DbContext and optionally configure `IdempotencyStorageOptions`. The package persists reusable idempotency state through EF Core. The application owns provider selection, schema/table policy, migrations, request scope, and the surrounding business operation.

## Starting inside the caller's transaction

`TryStart` can run in a transaction that the caller owns, so the entry, the business change and the completion
(`StageCompletion`) commit together. `TryStart` saves the context, including changes the caller already staged.

When two requests start the same operation at once, the primary key of the table decides. The second request waits until the
transaction of the first one ends and then gets the store's normal answer:

| First request | Second request gets |
| --- | --- |
| committed without completing | `Started` is false, and the entry is in progress |
| committed after `StageCompletion` | `Started` is false, and the entry is completed with its fingerprint |
| rolled back | `Started` is true: the second request owns the operation |

The same holds for two requests that restart one expired entry. The transaction of the second request stays usable: its save runs
behind a savepoint, so its staged changes are still pending and it can go on or commit. EF Core sets that savepoint in a
transaction begun on the context. The store sets it with the `SAVEPOINT` statement of PostgreSQL and SQLite when the context saves
without automatic savepoints, or when the connection takes part in a `System.Transactions` transaction (Npgsql enlists by default).
The store takes no lock of its own and does not retry.

Use read committed isolation, PostgreSQL's default. A repeatable read or serializable transaction cannot see the entry that the
first request committed, so the failed save propagates as `DbUpdateException`; roll the transaction back and run it again. A
`TransactionScope` is serializable unless its options say otherwise.

```csharp
await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
var start = await store.TryStart(operation, clock.GetUtcNow(), TimeSpan.FromMinutes(5), ct);
if (!start.Started)
{
    return Answer(start.ExistingEntry);
}

dbContext.Add(order);
await store.StageCompletion(operation, clock.GetUtcNow(), order.Id.ToString("N"), ct);
await dbContext.SaveChangesAsync(ct);
await transaction.CommitAsync(ct);
```

## Retention owner and purge

`TryStart` can record a nullable, indexed `RetentionOwner` (opaque, at most 128 characters) in a column of the
idempotency table. Entries started without an owner store `null`. The host owns the migration that creates the column
and its index.

`AddIdempotencyStore<TContext>()` also registers `IIdempotencyRetentionStore`. `PurgeExpired` deletes one batch of at
most `batchSize` entries whose last touch (completion time, else start time) is before the cutoff, oldest first with
scope and key as the tie-break. It selects the batch with `FOR UPDATE SKIP LOCKED`, so it skips rows locked by another
worker, and deletes exactly the selected rows in the same transaction (the transaction of the context, or one of its own). Entries whose owner is in the held set, and unattributed entries in the owner-tracked scope
prefix, are retained and counted; they do not use up the batch. Call it inside the transaction in which the host
checks its holds. A host that shares the table between features passes `scopePrefix` (for example `documents.`) to
limit the purge to its own scopes: entries outside the prefix are never read, counted or deleted, and an empty or
whitespace prefix is rejected. Without `scopePrefix` the purge covers the whole table. It requires the Npgsql EF Core provider. Retention periods, the tracked scopes, the held owners and purge evidence
stay in the host.

The overload that takes a `guard` (`Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>`)
lets the host check its holds against exactly the rows about to be deleted. `heldRetentionOwners` stays a pre-filter. The
store calls the guard once per batch, after selecting and locking the rows and before deleting, with the distinct non-null
owners of the selected rows (not at all when there are none). The guard returns the owners to keep, and the store deletes
only the selected rows whose owner is not returned. PostgreSQL READ COMMITTED gives each statement its own snapshot, so a
hold committed after a purge statement began is invisible to that statement; the guard runs in the same transaction under
the host's own locks (for example `PandaBear.SharedKernel.DispositionHold`). If the guard throws or its token is
cancelled, nothing is deleted and the exception propagates. `Held` counts the expired entries kept because their owner is
in `heldRetentionOwners` plus the selected entries kept because the guard returned their owner. Unattributed entries are
retained and counted as before and never reach the guard. The overload without a guard shares the same code path.

`Remove` deletes the entry of one operation (scope and key) and returns `true` when a row existed, `false` when none did or a
concurrent caller removed it first. It saves the context, works with any relational provider and ignores holds and owners.

Choose `PurgeExpiredThrough` when the host's retention policy includes an entry touched at the cutoff. The provider
uses an inclusive database comparison for both batch selection and retained counts. The same scope restriction,
locking, transaction and optional guard behavior applies.

## Reporting the removed entries

A host that must record which entries a purge removed, for example restore-replay history that a restored database
replays, calls `PurgeExpiredReporting` or `PurgeExpiredThroughReporting` with a `report` delegate
(`Func<IReadOnlyList<IdempotencyPurgedEntry>, CancellationToken, ValueTask>`). Selection, counts, scope restriction and
the optional guard follow the counting overloads. The delete reads the removed rows back with `RETURNING`, so the store
reports exactly the rows it deleted: their stored scope, key, start and completion times and retention owner, in the order
the batch selected them. It calls `report` once per batch with at most `batchSize` entries, after the delete and before
the transaction commits, and not at all when nothing was deleted; run the purge again for the next batch.

`report` runs in the purge transaction. Inside a transaction of the caller it runs in that transaction. Without one, the
store opens its transaction on the context (instead of on the bare connection, as the counting overloads do), so the host
can write its history through the same context and those writes commit with the delete. A rollback discards the delete and
everything `report` wrote in the transaction; anything the host keeps outside it, such as in memory, stays provisional until
the commit. If `report` throws or its token is cancelled, the exception propagates and the delete does not commit. A context
with a retrying execution strategy runs the purge inside that strategy, as for any transaction the host opens.

## Tables that depend on an entry

`IdempotencyEntryModel` lets another provider package map a table whose rows belong to an idempotency entry without seeing
the entry's entity class. `Entity(modelBuilder)` returns the entry's entity type while the model is built, so a relationship can
name it by its `Name` and use its schema; `Find(model)` returns it from a built model, and `ScopeProperty`, `KeyProperty` and
`StateProperty` name the properties whose columns a query addresses. The integration event inbox maps its duplicate
observations this way, with a cascading foreign key on the entry's scope and key.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version. The code requires the package's target runtime; integration examples assume application-owned host/provider configuration.

```text
dotnet add package PandaBear.SharedKernel.Idempotency.EntityFrameworkCore --version <validated-candidate-version> --source <private-candidate-feed>
```

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Idempotency.EntityFrameworkCore;

public static class Example
{
    public static IServiceCollection Register(IServiceCollection services)
        => services.AddIdempotencyStore<AppDbContext>();
}

public sealed class AppDbContext : DbContext;
```

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Idempotency.EntityFrameworkCore`. C# namespace: `SharedKernel.Idempotency.EntityFrameworkCore`. Assembly/project identity: `SharedKernel.Idempotency.EntityFrameworkCore`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
