# SharedKernel.ServiceDefaults

Aspire service defaults for ASP.NET Core and worker hosts, as one package instead of a `*.ServiceDefaults` project copied into every
repository. It follows the Aspire service-defaults contract: one call adds OpenTelemetry, health checks, service discovery and HTTP
resilience, and one call maps `/health` and `/alive`. Telemetry goes through the
[SharedKernel.Observability](../SharedKernel.Observability/README.md) privacy baseline.

The methods are named `AddApplicationDefaults` and `MapHealthEndpoints`, not the template's `AddServiceDefaults` and
`MapDefaultEndpoints`, and the telemetry step is `AddObservability`, not `ConfigureOpenTelemetry`. The template declares its methods in
`Microsoft.Extensions.Hosting`, so a host that keeps a template project, or imports that namespace, would otherwise get an ambiguous call
or bind to the template's method.

```csharp
using SharedKernel.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddApplicationDefaults(options => options.SensitiveTelemetryAttributes.Add("customer.document"));

var app = builder.Build();
app.MapHealthEndpoints();
app.Run();
```

## What `AddApplicationDefaults` adds

| Concern | What |
| --- | --- |
| Service discovery | `AddServiceDiscovery()`, and service discovery on every `HttpClient`; outside Development it resolves a service name only to `https` endpoints unless `AllowedServiceSchemes` says otherwise |
| HTTP resilience | `AddStandardResilienceHandler()` on every `HttpClient`, outside the discovery handler so each retry resolves again; unsafe methods are never retried; off with `AddResilience = false` |
| OpenTelemetry | `AddObservability()` (runtime metrics, service identity, log and span privacy processors), ASP.NET Core and `HttpClient` instrumentation, the application's own activity source, and every SharedKernel meter and source (`AddInstrumentation`) |
| Privacy | The shared baseline, plus the attribute names in `SensitiveTelemetryAttributes`; exceptions are not recorded on request spans |
| Export | The OTLP exporter, only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set (Aspire sets it for every resource) |
| Health | A liveness check named `self`, tagged `ServiceDefaultsExtensions.LiveTag` (`live`), and a readiness check named `stopping` that is unhealthy once the host is stopping |
| Stopping | In a web host, a middleware in front of the application's own that refuses new long-lived connections with `503` once the host is stopping; see [Stopping](#stopping) |
| Tracing filter | Requests to the health and liveness paths are not traced |

The privacy processors are registered before the OTLP exporter, so they run first. A host that adds an exporter of its own adds it after
this call for the same reason.

## Service-to-service schemes

A client address such as `https+http://catalog` asks service discovery for an HTTPS endpoint of `catalog` and, failing that, an HTTP
one. That fallback suits a development machine. Elsewhere it would let a missing or misnamed HTTPS endpoint turn into unencrypted
traffic without anyone deciding so, and therefore `AllowedServiceSchemes` decides which schemes a name may resolve to:

| `AllowedServiceSchemes` | Development | Any other environment |
| --- | --- | --- |
| empty (default) | every scheme | `https` only |
| listed, for example `https`, `http` | the listed schemes | the listed schemes |

With `https` only, `https+http://catalog` resolves to the HTTPS endpoint of `catalog`; when there is none the request leaves for
`https://catalog` and fails there. Where the platform encrypts the traffic between services itself and the services speak plain
HTTP to it, list both schemes, in configuration or in the `AddApplicationDefaults` callback:

```json
{
  "ServiceDefaults": {
    "AllowedServiceSchemes": [ "https", "http" ]
  }
}
```

The list replaces the default and applies in every environment, Development included. It is passed to
`ServiceDiscoveryOptions.AllowedSchemes` with `AllowAllSchemes` off, as
[Service discovery in .NET](https://learn.microsoft.com/dotnet/core/extensions/service-discovery#scheme-selection-when-resolving-https-endpoints)
describes; a host that configures `ServiceDiscoveryOptions` after `AddApplicationDefaults` overrides it. It filters resolution only:
an address the host writes with one scheme, such as `http://catalog`, is sent as written.

## Health endpoints

`MapHealthEndpoints` maps `HealthPath` (`/health`, every check: readiness) and `AlivePath` (`/alive`, only checks tagged
`live`: liveness). Both allow anonymous requests, set `Cache-Control: no-store`, and answer only the overall status as `text/plain`
(`Healthy`, `Degraded` or `Unhealthy`). They never show a check name, an exception or a dependency detail.

`Exposure` decides when they are mapped. The default is `HealthEndpointExposure.Always`, unlike the Aspire template, which maps them only in
Development: an AppHost's `WithHttpHealthCheck("/health")` and `WaitFor` need the endpoint in whatever environment the project runs, and a
container orchestrator probes a production host. Use `HealthEndpointExposure.DevelopmentOnly` for a host that must not answer probes in
production, and then add the AppHost health check only in Development too (see `WithHttpHealthCheckInAppHostEnvironment` in
[SharedKernel.Aspire.Hosting](../SharedKernel.Aspire.Hosting/README.md)).

### Keeping the endpoints off the public listener

By default the endpoints answer on every listener and for every host name, because whatever probes the host reaches it the way
clients do until a deployment says otherwise. Three settings narrow that; all are off by default, so nothing changes for a host
that does not set them:

| Setting | Effect |
| --- | --- |
| `HealthPorts` | The endpoints answer only requests that arrived on one of these local ports; any other request gets 404. The port is the one of the connection (`HttpContext.Connection.LocalPort`), so a client cannot choose it. |
| `HealthHosts` | The endpoints match only requests for these hosts, as `RequireHost` does: `internal.example.test`, `*.example.test`, `*:8081`. |
| `HealthCacheDuration` | One report answers later requests to the same endpoint for this long, and requests that arrive while the checks run wait for that run. The checks therefore run at most once per duration and endpoint, whatever the request rate. The response still says `Cache-Control: no-store`. |

`HealthPorts` is the setting that keeps the endpoints off a public listener: make the host listen on a second, internal port (for
example `ASPNETCORE_URLS=http://+:8080;http://+:8081`), expose only the first one to clients, set `HealthPorts` to the second, and
point every probe at it. `HealthHosts` matches the `Host` header, which the client writes, so it restricts the endpoints only where
something in front of the host fixes or filters that header; this is the limit the
[ASP.NET Core health check guidance](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks#use-health-checks-routing)
states for `RequireHost`. Both can be set together. Setting either one without moving the probes makes them fail, which is why
neither is the default.

`HealthCacheDuration` follows the
[Aspire guidance for health endpoints outside Development](https://aspire.dev/fundamentals/health-checks/#non-development-environments)
(cache the result, bound the work) without requiring the output-cache middleware in the host's pipeline. Keep it shorter than the
probe's own failure threshold: a report that is cached for five seconds is noticed up to five seconds late.

The deployment owns these values, so they are read from configuration; code can add to them in the `AddApplicationDefaults` callback:

```json
{
  "ServiceDefaults": {
    "HealthPorts": [ 8081 ],
    "HealthHosts": [ "*:8081" ],
    "HealthCacheDuration": "00:00:05"
  }
}
```

Calling `MapHealthEndpoints` without `AddApplicationDefaults` throws `InvalidOperationException`. Paths that do not
start with `/`, the same path for both endpoints, an empty health host, a health port outside 1 to 65535, a negative cache duration, an
allowed service scheme that is not a scheme name or a refusal that is not a `StoppingRefusal` value throw `ArgumentException` from `AddApplicationDefaults`; a configuration value that cannot be read throws `InvalidOperationException`
naming its key.

## Stopping

A web host that is told to stop first signals `IHostApplicationLifetime.ApplicationStopping` and only then stops its server. While the
stopping callbacks run, Kestrel still accepts connections. One of those callbacks is SignalR's: it closes every connection it has, a
Blazor Interactive Server circuit among them. The Blazor script and the SignalR clients reconnect at once, and a connection that
arrives before the server stops listening is accepted after everything that would have closed it has already run. The server then waits
for it until `HostOptions.ShutdownTimeout` (30 seconds by default) is over. One open browser tab is enough, and every other stopping
callback makes the time in which this can happen longer.

`AddApplicationDefaults` therefore registers a startup filter that puts one middleware in front of the application's own pipeline. It
reads `RefusalWhileStopping`:

| `RefusalWhileStopping` | Refused with `503` once `ApplicationStopping` is signalled | Health endpoints while stopping |
| --- | --- | --- |
| `NewConnections` (default) | Requests that start a long-lived connection: a request with an `Upgrade` header (a WebSocket handshake), an HTTP `CONNECT` (a WebSocket over HTTP/2), a `POST` to a path ending in `/negotiate` (the first request of a SignalR connection, `/_blazor/negotiate` for a circuit) and a request that accepts `text/event-stream` | `/health` answers `503 Unhealthy`, `/alive` is unchanged |
| `AllRequests` | Every request | Both are refused with `503` |
| `None` | Nothing | Unchanged |

A refusal is an empty `503 Service Unavailable` with `Cache-Control: no-store` and, over HTTP/1.x, `Connection: close`, so the client
opens a new connection for its next attempt and a load balancer can hand that to another instance. A request that is already in flight
when the host starts to stop is never refused; it finishes as before, within the shutdown timeout. Before the stop the middleware costs
one check of the stopping token per request.

What a visitor sees: the Blazor script shows its reconnection display and retries with its usual delays; a refused attempt counts as a
failed one, not as a rejected circuit. When the next instance answers, the circuit it asks for is not there, and the script resumes the
circuit from persisted state where the application persists it and reloads the page otherwise. That is what happens today in a stop
that does not hang.

Choosing a value:

- `NewConnections` changes nothing for ordinary requests, which the server answers until it stops listening. That matters where
  requests still arrive after the stop signal: Kubernetes removes a pod from its endpoints at the same time as it sends `SIGTERM`, not
  before, so a host that waits in a stopping callback to let that happen must keep answering. The readiness check tells whatever
  probes the host that it is leaving. Requests that start a long-lived connection in a way the list above does not name, a streamed
  download or a gRPC stream for example, are not refused.
- `AllRequests` is what IIS does for an application that is shutting down. It covers every kind of late request and turns each one
  into an error, so use it where the load balancer has stopped sending traffic before the host is told to stop, as the
  [host shutdown guidance](https://learn.microsoft.com/dotnet/core/extensions/generic-host#host-shutdown-in-web-server-scenarios)
  describes, or where a late `503` is better than a slow stop.
- `None` restores the behaviour of a host without this package.

The readiness check goes through `HealthCacheDuration` like every other check, so a cached report can say `Healthy` for that long
after the stop began. No delay before the stop is added: how long traffic needs to drain depends on what is in front of the host, and
a Kubernetes `preStop` hook or the platform's own drain setting does it without making every stop slower.

The value is the deployment's to choose, in configuration or in the `AddApplicationDefaults` callback:

```json
{
  "ServiceDefaults": {
    "RefusalWhileStopping": "AllRequests"
  }
}
```

The middleware runs before the application's own because it is a startup filter. Startup filters that are registered before
`AddApplicationDefaults` put their middleware in front of it; call `AddApplicationDefaults` first. A worker host has no request
pipeline, so only the readiness check applies there.

## Planned maintenance

`builder.AddHttpMaintenanceReadiness()` reads `Maintenance:Enabled` (`Maintenance__Enabled`; absent means off, a value other than
`true` or `false` fails the start) and, when it is on, adds an unhealthy `planned-maintenance` readiness check. Pass the result to
`app.UseHttpMaintenance(enabled, browser)`, which answers every request except the health endpoints with `503`, a small HTML page
for a browser host and `application/problem+json` for an API host, both `no-store`. `HttpMaintenanceConfiguration`
in `SharedKernel.AspNetCore` names the switch so an AppHost can set it (`SharedKernel.Aspire.Hosting`).

## Infrastructure telemetry

The host-level meters, activity sources, Npgsql, gRPC client and Entity Framework Core telemetry live in
`SharedKernel.Observability.EntityFrameworkCore` (`AddInfrastructureTelemetry`), which a host with a database adds after
`AddApplicationDefaults`.

## Options

The settings a deployment owns are read from the `ServiceDefaults` configuration section (`ServiceDefaultsOptions.SectionName`)
before the `AddApplicationDefaults` callback runs, so the callback sees and can change them. The other options are set in code only.

| Option | Default | Meaning |
| --- | --- | --- |
| `HealthPath` | `/health` | Readiness endpoint, every check |
| `AlivePath` | `/alive` | Liveness endpoint, checks tagged `live` |
| `Exposure` | `Always` | `Always` or `DevelopmentOnly` |
| `HealthPorts` | empty | Local listener ports the health endpoints answer on; empty answers on every listener. Configuration: `ServiceDefaults:HealthPorts` |
| `HealthHosts` | empty | Hosts the health endpoints match, as `RequireHost`; empty matches every host. Configuration: `ServiceDefaults:HealthHosts` |
| `HealthCacheDuration` | `00:00:00` | How long one health report answers later requests; zero runs the checks for every request. Configuration: `ServiceDefaults:HealthCacheDuration` |
| `AllowedServiceSchemes` | empty | URI schemes a service name may resolve to; empty allows every scheme in Development and `https` only elsewhere. Configuration: `ServiceDefaults:AllowedServiceSchemes` |
| `RefusalWhileStopping` | `NewConnections` | What a web host refuses with `503` once it is stopping: `NewConnections`, `AllRequests` or `None`. Configuration: `ServiceDefaults:RefusalWhileStopping` |
| `AddResilience` | `true` | Standard resilience handler on every `HttpClient` |
| `ConfigureResilience` | `null` | Changes the shared standard resilience options; unsafe-method retries stay off |
| `SensitiveTelemetryAttributes` | empty | Extra attribute names to remove from logs and spans, compared without case; they cannot permit a name the baseline removes |

## Package identity and availability

Package ID: `PandaBear.SharedKernel.ServiceDefaults`. C# namespace: `SharedKernel.ServiceDefaults`. Assembly/project identity: `SharedKernel.ServiceDefaults`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
