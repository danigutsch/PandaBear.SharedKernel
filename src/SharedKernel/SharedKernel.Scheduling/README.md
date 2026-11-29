# SharedKernel.Scheduling

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Lightweight scheduling primitives for hosted .NET services.

## What it provides

- `PollingBackgroundService`: drains available work in batches, then waits for the next poll.
- `BatchDrain`: drains available work once under a caller-owned schedule and observation lifetime.
- OpenTelemetry source and meter named `SharedKernel.Scheduling`.
- Stable low-cardinality telemetry tags for service name, outcome, item count, and error type.

## What it does not provide

This package is not a durable scheduler, queue, or job store. Callers remain responsible for
persistence, locking, idempotency, retries, and business-specific state.

## Caller-owned scheduling

Create a `BatchDrain` with a stable service name and the host's `IMeterFactory`, and keep it for the lifetime of the
worker. Call `Run` when the caller schedules a cycle and pass a delegate that processes one batch and returns its item
count. `Run` invokes batches through the first empty result, forwards the cancellation token, and propagates batch failures.

Use a separate drain for each concurrently active cycle. Multiple instances with the same service name and meter factory
share one gauge series. Its value is zero while all registered instances are idle. Disposing an instance removes
its observation immediately. The caller still owns any active batch and can complete or cancel it independently.

## Meter per host

`BatchDrain(serviceName, meterFactory)` and the `PollingBackgroundService(logger, serviceName, pollInterval, meterFactory)`
constructor create the `SharedKernel.Scheduling` meter through the `IMeterFactory` of the host's dependency-injection
container, as .NET's guidance for [getting a meter through dependency
injection](https://learn.microsoft.com/dotnet/core/diagnostics/metrics-instrumentation#get-a-meter-via-dependency-injection)
describes. Every drain and polling service of one factory shares that meter and its instruments, and the active-batch gauge
reports only their batches. Several hosts in one process, such as in-process test hosts, therefore keep separate series, and
a test reads its own host's measurements through a reader scoped to that factory, as in [testing custom
metrics](https://learn.microsoft.com/dotnet/core/diagnostics/metrics-instrumentation#test-custom-metrics). A host built with
`Host.CreateApplicationBuilder` or `WebApplication.CreateBuilder` registers `IMeterFactory`; another container calls
`services.AddMetrics()`. The factory owns and disposes the meter.

The constructors without a meter factory keep the process-wide meter: every drain and polling service of the process with the
same service name shares one gauge series there. Instrument names, units, descriptions and attributes are the same on both.

## Telemetry

An override of `ExecuteDrainCycle` can wrap the entire cycle with a caller-owned observation.
Await the base implementation once to preserve batch draining and its telemetry. A returned cycle
ends with an empty batch. A thrown exception or host cancellation remains visible to the wrapper.
The polling delay starts after the wrapper returns or the polling loop handles its failure.

Both drain entry points emit the same batch, item, active age, and cycle instrumentation:

- Activity name: `scheduling.poll`
- Duration metric: `sharedkernel.scheduling.polling.cycle.duration`, unit `s`, with the shared duration buckets
- Active batch duration gauge: `sharedkernel.scheduling.polling.batch.active.duration`, unit `s`
- Batch counter: `sharedkernel.scheduling.polling.batches`
- Item counter: `sharedkernel.scheduling.polling.items`

The polling host also emits `sharedkernel.scheduling.polling.failures` when it handles a failure and continues polling.

Attributes: `sharedkernel.scheduling.service.name`, `sharedkernel.scheduling.outcome` (`success`, `cancelled`, `error`),
`sharedkernel.scheduling.item_count` and `error.type` (the full exception type name). See the
[telemetry standard](../../../docs/telemetry.md).

The active batch gauge measures elapsed time from the start of the current batch, including the
first one. It reports zero while the running worker waits for work and omits workers that have
never started or are stopping. Workers with the same service name and meter (see [Meter per host](#meter-per-host))
report one series with the longest active batch. Use a stable, code-chosen `sharedkernel.scheduling.service.name` and tune alert thresholds
to the expected batch length. When an exporter caches its last observation, require fresh
and increasing measurements before alerting on a long-running batch.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Scheduling`. C# namespace: `SharedKernel.Scheduling`. Assembly/project identity: `SharedKernel.Scheduling`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
