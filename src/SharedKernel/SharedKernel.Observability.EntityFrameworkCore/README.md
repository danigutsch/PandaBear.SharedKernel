# SharedKernel.Observability.EntityFrameworkCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

OpenTelemetry for a host that has a database and gRPC clients.

## Usage

```csharp
builder.AddApplicationDefaults();
builder.AddInfrastructureTelemetry("Company.*");
```

`AddInfrastructureTelemetry` adds, after `AddApplicationDefaults` of `SharedKernel.ServiceDefaults`:

- the host's own meters and activity sources, by name pattern;
- the native `Npgsql` meter, reduced to the tags `db.client.connection.pool.name`, `db.client.connection.state` and
  `db.system.name`, so a command text or server address never leaves the process;
- gRPC client tracing and Entity Framework Core tracing.

It also keeps OpenTelemetry the only logging provider: it removes every provider registered before it and adds OpenTelemetry
again, and the privacy processors of the service defaults keep applying. Call it once per host.

The package adds `OpenTelemetry.Instrumentation.EntityFrameworkCore` and `OpenTelemetry.Instrumentation.GrpcNetClient`, which are
still prerelease (1.x beta) upstream.
