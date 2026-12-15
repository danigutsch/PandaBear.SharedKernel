# SharedKernel.Testing.EventSourcing

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

In-memory `IEventStore` for SharedKernel and application test suites, with call recording and hooks that make a call fail, cancel or
report a revision conflict.

## Usage

```csharp
using SharedKernel.Testing.EventSourcing;

var store = new InMemoryEventStore();
store.Seed(StreamId.From("tour-1"), new TourCreated(id));
store.ConflictNext();
store.FailNext(EventStoreOperation.Load, new IOException("read failed"));

await handler.Handle(command, ct);

store.CallCount(EventStoreOperation.Append).ShouldBe(2);
store.Envelopes.Select(envelope => envelope.Data).ShouldContain(e => e is TourPublished);
```

## Contract

`InMemoryEventStore` is thread-safe and stores the event objects as they are, without serializing them:

- Appends take global, increasing positions and per-stream revisions starting at 1, and check the expected revision the way the
  PostgreSQL store does: `Any` always passes, `NoStream` needs an empty stream, a revision needs that exact revision; otherwise the
  append throws `ExpectedStreamRevisionConflictException` and stores nothing.
- A causation event identifier must be nonempty and is stored on every appended envelope.
- `Load` returns a stream's events after a revision in order, `LoadAfter` returns up to `maxCount` events across streams after a
  position in position order. A missing stream loads as empty.
- Every call is recorded in `Calls` before any hook runs, then throws `OperationCanceledException` when the caller's token is cancelled.

Hooks:

- `FailNext` and `FailAlways` make the next or every call of an `EventStoreOperation` throw the chosen exception; `ClearFailures`
  removes them.
- `CancelNext` and `CancelAlways` throw `OperationCanceledException` although the token is not cancelled.
- `ConflictNext` makes the next append throw a revision conflict, whatever its expected revision.
- `AppendRule` runs under the store's lock after the revision check with the stream, the events and a snapshot of every stream; it
  throws to reject the append, so an application can model a unique index (for example one slug per stream) without a copy of the store.
- `Seed` stores an envelope, or events, without a check, a rule or a recorded call.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Testing.EventSourcing`. C# namespace: `SharedKernel.Testing.EventSourcing`. Assembly/project identity: `SharedKernel.Testing.EventSourcing`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
