# SharedKernel.AspNetCore.RateLimiting

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Remote-IP fixed-window rate-limit policies, process-local or shared across replicas through a store, and rate-limit rejection
telemetry for ASP.NET Core. The package does not define policy names or limits; each consuming application owns them.

## What is inside

- `AddRemoteIpFixedWindowPolicy` and `AddRemoteIpFixedWindowPolicies` (with `RemoteIpFixedWindowRateLimitPolicy`): fixed-window
  policies partitioned by remote IP address, with no queueing and status code 429. IPv4-mapped IPv6 addresses are normalized
  to IPv4, and an IPv4 address is one client. IPv6 clients are partitioned by network prefix, /64 by default
  (`DefaultIPv6PrefixLength`), because a client that is assigned a prefix can use any address in it; see
  [IPv6 prefixes](#ipv6-prefixes). Applications behind reverse proxies must configure and trust forwarded headers before the limiter runs (see
  `AddConfiguredTrustedForwardedHeaders` in `PandaBear.SharedKernel.AspNetCore`).
- Startup check: outside Development, a host with a remote-address policy does not start until its settings name the trusted
  reverse proxies (`KnownProxies` or `KnownNetworks`) or state that clients connect directly (`DirectClientConnections`).
  `AddConfiguredTrustedForwardedHeaders`, `AddRateLimitEventTelemetry` and `AddSharedFixedWindowRateLimiting` register the check;
  `DeclareRemoteAddressPolicy` puts an application-owned policy that partitions by `RemoteIpAddress` under it. See
  [Client address trust](../SharedKernel.AspNetCore/README.md#client-address-trust).
- `AddSharedRemoteIpFixedWindowPolicy` (with `AddSharedFixedWindowRateLimiting`): a remote-IP fixed-window policy whose allowance
  every replica of the host spends together through the registered `ISharedFixedWindowStore`, such as the Redis store of
  [SharedKernel.AspNetCore.RateLimiting.Redis](../SharedKernel.AspNetCore.RateLimiting.Redis/README.md). The store answers each
  decision, so `AttemptAcquire` defers to `AcquireAsync`, which the middleware awaits; a refusal reports when the window resets as
  `RetryAfter`. While the store does not answer (`SharedFixedWindowStoreUnavailableException`), each decision falls back to a
  process-local fixed window with the same limit, so the host stays available and each replica still limits a client; each fallback is
  counted and the outage is logged once when it starts and once when it ends. Without a registered store the policy is process-local
  and says so once, as a warning outside Development. It partitions IPv6 clients by prefix as the process-local policy does, so
  the store holds one key per prefix. Store keys are `{policyName}:{digest}` with a SHA-256 digest of the address or prefix, never
  the address; the digest keeps addresses out of the store but is no anonymization, because the IPv4 address space can be hashed in
  full. See [Telemetry](../../../docs/telemetry.md#sharedkernelaspnetcoreratelimiting).
- `AddRateLimitEventTelemetry`: logs and counts each rejection with the policy name; an existing `OnRejected` callback keeps
  running afterwards. See [ASP.NET Core error and security telemetry](../../../docs/aspnetcore-error-and-security-telemetry.md).
- `UseNoStoreRetryAfterRejection` (opt-in): answers a rejection with 429 that browsers and proxies never store (`Cache-Control:
  no-store`, `Pragma: no-cache`, an expired `Expires`) and with `Retry-After` in whole seconds, rounded up, when the limiter reports when
  a permit is available. A callback already set on `OnRejected` runs afterwards. Call it inside `AddRateLimiter(options => ...)`.

## Install

```sh
dotnet add package PandaBear.SharedKernel.AspNetCore.RateLimiting
```

```csharp
using SharedKernel.AspNetCore.RateLimiting;

builder.Services.AddRateLimiter(options =>
    options.AddRemoteIpFixedWindowPolicy("login", permitLimit: 5, window: TimeSpan.FromMinutes(1)));
builder.Services.AddRateLimitEventTelemetry();

var app = builder.Build();
app.UseRateLimiter();
app.MapPost("/login", () => Results.Ok()).RequireRateLimiting("login");
```

## IPv6 prefixes

Behaviour change: the remote-IP policies used to give every IPv6 address an allowance of its own. They now give every address
with the same first 64 bits one allowance, so `2001:db8:1:2::1` and `2001:db8:1:2:aaaa::7` are one client and `2001:db8:1:3::1`
is another. IPv4 and IPv4-mapped addresses are partitioned as before. Clients that share a /64, such as the devices of one
household, now share an allowance, as devices behind one IPv4 address already did. Shared store keys of IPv6 clients change with
the partition, so their counts start again once when replicas are upgraded.

Pass a prefix length from 1 to 128 to partition differently: the length your network assigns to one customer, such as 56 or 48, or
128 for whole addresses as before.

```csharp
options.AddRemoteIpFixedWindowPolicy("public-reads", permitLimit: 120, window: TimeSpan.FromMinutes(1), ipv6PrefixLength: 56);
options.AddSharedRemoteIpFixedWindowPolicy("visitors", permitLimit: 120, window: TimeSpan.FromMinutes(1), ipv6PrefixLength: 56);
options.AddRemoteIpFixedWindowPolicies(
    [new RemoteIpFixedWindowRateLimitPolicy("exports", PermitLimit: 10, TimeSpan.FromMinutes(1)) { IPv6PrefixLength = 48 }]);
```

## Migrating from SharedKernel.AspNetCore

`AspNetCoreRateLimitingExtensions` and `RemoteIpFixedWindowRateLimitPolicy` moved from `PandaBear.SharedKernel.AspNetCore`
(namespace `SharedKernel.AspNetCore`) into this package and namespace `SharedKernel.AspNetCore.RateLimiting`. Add the package
reference and replace `using SharedKernel.AspNetCore;` with `using SharedKernel.AspNetCore.RateLimiting;` where they are used.

`AddSecurityEventTelemetry()` was split by concern: call `AddRateLimitEventTelemetry()` from this package for rate-limit
rejections and `AddAuthenticationEventTelemetry()` from `PandaBear.SharedKernel.AspNetCore.Authentication` for JWT bearer
events. Meter, instrument, tag and log event names are unchanged.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AspNetCore.RateLimiting`. C# namespace: `SharedKernel.AspNetCore.RateLimiting`.
Assembly/project identity: `SharedKernel.AspNetCore.RateLimiting`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured
local/private feed. This README does not imply availability on nuget.org.
