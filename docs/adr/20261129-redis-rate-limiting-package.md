# Redis rate-limiting package

Date: 2026-11-29. Status: accepted.

The Redis store of the shared fixed-window rate-limit policies lives in its own adapter package,
`PandaBear.SharedKernel.AspNetCore.RateLimiting.Redis`, as [package development](../package-development.md#provider-packages) requires
for a provider SDK. The store seam (`ISharedFixedWindowStore`), the partition limiter, the remote-IP policy helper and their telemetry
stay in `PandaBear.SharedKernel.AspNetCore.RateLimiting`, so most hosts, which keep process-local allowances, do not restore
StackExchange.Redis.

## Decision

- **No Aspire client integration.** The package references `StackExchange.Redis` directly, at the version that the pinned Aspire Redis
  integrations resolve, so a host that also uses them gets one client. An Aspire client integration would add its health check,
  OpenTelemetry instrumentation and configuration packages, and the store needs a connection with its own fail-fast settings anyway.
- **No health check.** A Redis outage degrades the quotas to process-local allowances instead of failing readiness.

## Rejected alternatives

- The Aspire Redis client integration, for the reasons above.
- A readiness health check on the Redis connection: it would take every replica out of service during an outage that the limiter can
  survive.

## Cost

- During an outage the limits are silently weaker: each replica grants its own allowance, so a client gets up to N times the limit across
  N replicas. The fallback is counted and logged, not alerted on by readiness.
- The StackExchange.Redis pin follows Aspire's; a major upstream line waits until Aspire adopts it.
- Redis becomes a shared test service, with an integration test project that runs against a real server.

Policy names, limits, routes and key prefixes stay in each application. The
[package README](../../src/SharedKernel/SharedKernel.AspNetCore.RateLimiting.Redis/README.md) describes the store.
