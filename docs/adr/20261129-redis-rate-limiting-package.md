# Redis rate-limiting package

Date: 2026-11-29. Status: accepted.

The Redis store of the shared fixed-window rate-limit policies lives in a new package,
`PandaBear.SharedKernel.AspNetCore.RateLimiting.Redis` (project, assembly and namespace
`SharedKernel.AspNetCore.RateLimiting.Redis`). The store seam, the partition limiter, the remote-IP policy helper and their telemetry
stay in `PandaBear.SharedKernel.AspNetCore.RateLimiting`
([#659](https://github.com/danigutsch/PandaBear.SharedKernel/issues/659)).

## Why a separate package

- Every consumer of `SharedKernel.AspNetCore.RateLimiting` would otherwise restore StackExchange.Redis and its transitive packages,
  although most hosts keep process-local allowances.
- The seam (`ISharedFixedWindowStore`) needs no provider, so a host can bring another store and still use the limiter, its fallback
  and its telemetry.
- `LibraryBoundaryFiles` already allows a Redis package reference only in a project whose name marks it as a Redis adapter.

## Dependencies and cost

- One more package and preview surface, with a public API baseline, a README and an integration test project
  (`SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration`) that runs against a real Redis.
- `StackExchange.Redis` 2.13.17 and its `Pipelines.Sockets.Unofficial` 2.2.16, the versions that Aspire 13.6.5's Redis integrations
  resolve, so a host that also uses them gets one client. Upstream 3.x is a major line that Aspire 13.6.5 does not use yet. The package
  takes no Aspire client integration: that would add its health check, OpenTelemetry instrumentation and configuration packages, and
  the store needs a connection with its own fail-fast settings anyway. The package keeps no lock file (`lockExemptProjects`).
- Redis becomes a shared test service: `SharedKernel.TestServices.Host` starts one Redis server for the `services` slice, and
  `tests/SharedKernel.Redis.Testing` borrows it or starts one on demand, as PostgreSQL and Umami do.

## Rules for the package

- It holds Redis stores for the seams of `SharedKernel.AspNetCore.RateLimiting` and nothing else.
- Policy names, limits, routes and key prefixes stay in each application.
- It registers no health check: an outage degrades the quotas to process-local allowances instead of failing readiness.

Registry publication, releases, and consumer adoption remain separate actions.
