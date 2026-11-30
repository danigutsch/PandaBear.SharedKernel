# SharedKernel.AspNetCore.RateLimiting.Redis

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

A Redis store for the shared fixed-window rate-limit policies of
[SharedKernel.AspNetCore.RateLimiting](../SharedKernel.AspNetCore.RateLimiting/README.md), so every replica of a host spends one
allowance per client instead of one each. The ASP.NET Core rate limiter keeps its counters in each process, so with N replicas a
client gets N times the configured limit
([Rate limiting with multiple app instances](https://learn.microsoft.com/aspnet/core/performance/rate-limit#rate-limiting-with-multiple-app-instances)).
The package does not define policy names, limits or routes; each consuming application owns them.

## What is inside

- `AddRedisSharedFixedWindowStore(connectionName, keyPrefix)` on a host builder: registers the shared fixed-window telemetry and,
  when `ConnectionStrings:{connectionName}` is set, a Redis store on a connection of its own. Without the connection string the host
  has no store and the shared policies stay process-local, which suits test hosts.
- One atomic Lua script per decision: `INCRBY` adds the permits, and `PEXPIRE` gives a key without an expiry the window in
  milliseconds, so the first permit of a window starts it and Redis removes the key when it ends. Every replica runs the same script,
  so Redis serializes the increments and no replica can overspend a window.
- Fail-fast client settings: `AbortOnConnectFail = false` (keep reconnecting) and `BacklogPolicy.FailFast` (no command backlog while
  disconnected). A decision waits at most 250 milliseconds for its answer. A `RedisException` or a timeout becomes
  `SharedFixedWindowStoreUnavailableException`, and the policy falls back to its process-local window and counts the fallback.
- A budget of its own for the first connection: the store starts connecting when the host starts, without holding the start back,
  and the connection has the `connectTimeout` of the connection string (5 seconds by default), counted from that moment. A decision
  that arrives inside the budget waits for the connection and is counted in Redis, so a replica whose first connection is slow
  neither falls back nor logs a `SharedStoreUnavailable`/`SharedStoreRestored` pair at startup. When the budget ends without a
  connection, the waiting decisions and every later one fall back at once, the outage is logged, and the client keeps reconnecting.
  A host with Redis down therefore still starts and admits requests on the process-local allowance; until the budget ends, a
  request to a shared policy can wait for up to the rest of it, so lower `connectTimeout` (`cache:6379,connectTimeout=1000`) to
  bound that wait. In a host that is built and never started, the first decision starts the connection and its budget.
- No health check: a Redis outage degrades the quotas to process-local allowances instead of taking every replica out of readiness.

## Install

```sh
dotnet add package PandaBear.SharedKernel.AspNetCore.RateLimiting.Redis
```

```csharp
using SharedKernel.AspNetCore.RateLimiting;
using SharedKernel.AspNetCore.RateLimiting.Redis;

builder.AddRedisSharedFixedWindowStore("cache", keyPrefix: "myapp:rate-limit:");
builder.Services.AddRateLimiter(options => options
    .AddSharedRemoteIpFixedWindowPolicy("public-reads", permitLimit: 120, window: TimeSpan.FromMinutes(1))
    .UseNoStoreRetryAfterRejection());

var app = builder.Build();
app.UseForwardedHeaders(); // trusted proxies first, so the policy sees the client address
app.UseRateLimiter();
```

The connection string uses the StackExchange.Redis format, as an Aspire Redis resource provides it under `ConnectionStrings`. The
store opens a connection of its own instead of reusing a client that an Aspire Redis integration registered, so that client keeps its
own backlog and health-check settings. Keys are `{keyPrefix}{policyName}:{digest}`, where the digest is the first 128 bits of the
SHA-256 hash of the client address; choose a prefix per application and environment when they share a Redis.

## Dependencies

`StackExchange.Redis` 2.13.17, the version Aspire 13.6.5's Redis integrations use, which brings `Pipelines.Sockets.Unofficial`. The
package takes no Aspire client integration.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AspNetCore.RateLimiting.Redis`. C# namespace: `SharedKernel.AspNetCore.RateLimiting.Redis`.
Assembly/project identity: `SharedKernel.AspNetCore.RateLimiting.Redis`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured
local/private feed. This README does not imply availability on nuget.org.
