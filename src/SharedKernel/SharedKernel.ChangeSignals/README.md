# SharedKernel.ChangeSignals

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Change signals tell a page or a worker that data changed, so it loads the data again instead of polling for it.

## What it provides

- `IChangeSignals`: subscribe a handler to one or more topics, and read a `Position` that grows with every signal.
- `ChangeTopic`: a channel and an optional key. `ChangeSignal`: the change of one topic, or a catch-up.
- `ChangeSignalHub`: delivers signals to the subscribers of one process. It is the in-memory implementation, and the
  building block that a provider package feeds.
- `AddInMemoryChangeSignals` for tests and single-process hosts, and `AddChangeSignalHub` for provider packages.

## What it does not provide

A signal carries no data, only what changed. This package is not a message bus, an outbox or a durable queue: a signal that
nobody was subscribed to is gone, and signals do not leave the process. A provider package carries them between processes.

The package has no dependency beyond the dependency-injection and logging abstractions of the .NET shared framework.

## Topics

A topic is a channel, such as `runs`, and optionally the key of the one thing that changed, such as a run's identifier.
Channels and keys are compared ordinally. The host names its channels when it registers the signals; subscribing to or
publishing on another channel throws an `ArgumentException`, so a misspelled channel fails at once.

| Received change | Reaches the subscribers of |
| --- | --- |
| Channel `runs`, key `42` | `runs` with key `42`, and `runs` without a key |
| Channel `runs`, no key | `runs`, whatever their key: everything on the channel may have changed |
| Catch-up | Everything |

## Catch-ups

A catch-up (`ChangeSignal.CatchUp`, `IsCatchUp`) means that notices may have been missed, so the subscriber loads
everything again. A subscriber receives one in two cases:

- The source says so, with `ChangeSignalHub.PublishCatchUp()`. A provider does this each time it connected.
- The subscriber's own queue overflowed, as described below.

Signals are hints. Code that must never show stale data loads when it starts, loads again on every catch-up, and compares
`Position` around its own queries: read it before a query, and when it differs later, something was signaled since.

## Subscribing

```csharp
public sealed class RunWatcher(IChangeSignals signals, RunReader runs)
{
    public IDisposable Watch(string runId, Action<Run?> show)
        => signals.Subscribe(
            [new ChangeTopic("runs", runId)],
            async (signal, ct) => show(await runs.Find(runId, ct)));
}
```

`RunReader` stands for the application's own query. The handler loads the run again whether the signal is a change or a
catch-up; the signal says only that something changed.

- The handler never runs on the publisher's thread. It runs on the thread pool, one signal at a time for one subscription,
  in the order the signals were received. A Blazor component therefore calls `InvokeAsync` inside its handler.
- The handler is asynchronous (`Func<ChangeSignal, CancellationToken, ValueTask>`): the next signal waits until the returned
  task completed. A synchronous handler returns `ValueTask.CompletedTask`.
- Each subscription has its own bounded queue (`ChangeSignalHub.DefaultSubscriberQueueCapacity`, 64, unless the host sets
  another capacity). When a handler is so slow that the queue overflows, the queued and the overflowing signals become
  exactly one catch-up for that subscription. No signal is dropped silently, and other subscriptions are not affected.
- A handler that throws is logged as an error (event `ChangeSignalHandlerFailed`, with the exception) and receives the next
  signal. A failure never stops delivery to that subscription or to another one.
- Disposing the subscription unsubscribes, also from inside the handler. It cancels the token passed to the handler, drops
  what is still queued, and does not wait for a running handler.

## Registering

```csharp
builder.Services.AddInMemoryChangeSignals(["runs", "jobs"]);
```

`AddInMemoryChangeSignals` registers one `ChangeSignalHub` as itself and as `IChangeSignals`. Code that changes data
resolves the hub and calls `Publish(new ChangeTopic("runs", runId))`; tests do the same. A second registration of change
signals throws an `InvalidOperationException`. The hub logs to the host's `ILogger<ChangeSignalHub>`, or nowhere when the
host registered no logging.

The service provider disposes the hub. `Dispose` ends every subscription and cancels the running handlers; `DisposeAsync`
also waits until each handler returned. After that, `Publish` and `PublishCatchUp` do nothing and `Subscribe` throws an
`ObjectDisposedException`.

## Writing a provider

A provider package that receives notices from a database or a broker needs no access to internals:

1. Register the hub with `services.AddChangeSignalHub(channels, subscriberQueueCapacity)`. It refuses a second
   registration of change signals, whichever method made the first.
2. Resolve `ChangeSignalHub` in the listener. `Channels` lists the channels to listen on.
3. Call `Publish(new ChangeTopic(channel, key))` for each notice, with a `null` key when the notice names none, and
   `PublishCatchUp()` whenever notices may have been missed, such as after every connect.

`Publish` and `PublishCatchUp` are safe to call from any thread, return without waiting for a handler, and count into
`Position` whether or not anyone is subscribed.
