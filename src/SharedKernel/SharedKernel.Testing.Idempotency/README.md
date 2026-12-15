# SharedKernel.Testing.Idempotency

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

In-memory `IIdempotencyStore` and `IIdempotencyRetentionStore` for SharedKernel and application test suites, with call recording and hooks that make a call fail, cancel or
report a competing entry.

## Usage

```csharp
using SharedKernel.Testing.Idempotency;

var store = new InMemoryIdempotencyStore();
store.FailNext(IdempotencyStoreOperation.Complete, new InvalidOperationException("complete failed"));
store.ConflictWith(new IdempotencyEntry(operation, IdempotencyEntryState.Completed, now, now, "fingerprint"));

await handler.Handle(command, ct);

store.CallCount(IdempotencyStoreOperation.TryStart).ShouldBe(1);
store.Calls.ShouldContain(call => call.Kind == IdempotencyStoreOperation.Complete && call.ResultFingerprint == "fingerprint");
```

## Contract

`InMemoryIdempotencyStore` is thread-safe and keeps the claim rules of a durable store:

- The first start of an operation wins. A completed entry, or a started entry whose lock has not expired, is returned as already started;
  a started entry without a lock duration never expires; an expired started entry is restarted.
- `Complete` and `StageCompletion` store a completed entry that keeps the start time and the retention owner of the started entry. Staging
  is visible at once because the double has no unit of work; the call is recorded under its own operation.
- Every call is recorded in `Calls` before any hook runs, then throws `OperationCanceledException` when the caller's token is cancelled.

Hooks:

- `FailNext` and `FailAlways` make the next or every call of an `IdempotencyStoreOperation` throw the chosen exception;
  `ClearFailures` removes them.
- `CancelNext` and `CancelAlways` throw `OperationCanceledException` although the token is not cancelled, as a store whose own timeout
  was cancelled would.
- `ConflictWith(entry)` makes every start of the entry's operation report it as already started. `ConflictNext(state)` makes the next
  start of any operation report an entry in that state.
- `Seed(entry)` stores an entry without recording a call; `Find(operation)` reads one without recording a call.

`InMemoryIdempotencyStore` also implements `IIdempotencyRetentionStore`. A purge selects the expired entries (exclusive cutoff, or inclusive for the `Through` overloads), keeps held owners and, in an owner-tracked scope, entries without an owner, restricts itself to `scopePrefix`, deletes up to the batch size oldest first, lets the guard keep owners of the selected batch, and passes the deleted entries to the report. `Remove` deletes one entry. All four purge methods are recorded as `IdempotencyStoreOperation.PurgeExpired` with no operation, and `Remove` as `IdempotencyStoreOperation.Remove`, so the failure and cancellation hooks apply to them too.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Testing.Idempotency`. C# namespace: `SharedKernel.Testing.Idempotency`. Assembly/project identity: `SharedKernel.Testing.Idempotency`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
