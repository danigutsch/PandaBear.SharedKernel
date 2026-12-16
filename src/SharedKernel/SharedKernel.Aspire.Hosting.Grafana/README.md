# SharedKernel.Aspire.Hosting.Grafana

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Aspire hosting integration for a local Grafana LGTM observability stack.

## Usage

```csharp
builder.AddGrafanaLgtmStack(configurationRoot: "observability");
```

The stack adds Grafana, Loki, Tempo, Prometheus, and an OpenTelemetry Collector gateway that applies a shared privacy
configuration before it forwards the telemetry of the AppHost. `configurationRoot` is the application folder. It must hold
`otel-collector` (`privacy.yaml` and `config.yaml`), which is application policy. The `grafana`, `loki`, `prometheus` and
`tempo` folders are optional: the package ships working defaults and the dashboards below. Each resource is also available on
its own, for example `AddGrafana`, `AddLoki`, and `AddOpenTelemetryCollectorGateway`. The images are pinned by tag and digest.

## Shipped dashboards and overrides

The package embeds the dashboards of the SharedKernel packages whose telemetry they read, listed by `GrafanaDashboardCatalog`
with the owning package: `event-store` (`PandaBear.SharedKernel.EventSourcing.Npgsql`), `mediator`
(`PandaBear.SharedKernel.Mediator`), `polling-liveness` (`PandaBear.SharedKernel.Scheduling`), `npgsql-client-pools` and
`postgresql-observability` (`PandaBear.SharedKernel.Observability.Npgsql`), `http-platform`
(`PandaBear.SharedKernel.AspNetCore`), `runtime`, `logs` and `traces` (`PandaBear.SharedKernel.Observability`) and
`collector-gateway` (this package). They carry no application names; `polling-liveness` and `http-platform` choose the
service through a dashboard variable. A dashboard changes together with the instruments it queries, because both ship from the
same repository version. The package tests check every metric, label and span attribute they query against the telemetry names
that the libraries emit, and `docs/telemetry.md` is the metric catalog they are also checked against.

`AddGrafana` stages the shipped dashboards, the default datasources and the dashboard provider, and the files of
`<configurationRoot>/grafana` into one folder below the temporary directory and mounts that folder read-only.
Add application dashboards to `<configurationRoot>/grafana/dashboards`. A dashboard of the application with the UID of a shipped
dashboard replaces it, whatever its file name; a file named like a shipped dashboard but carrying another UID is rejected. Any other
file under `provisioning` (datasources, alerting) replaces the shipped file at the same relative path. The same rule applies to
`loki/loki.yaml`, `tempo/tempo.yaml` and `prometheus/prometheus.yml`. Check the application dashboards with
`dotnet docs grafana check --dashboards <folder>` and the running stack with `dotnet docs grafana verify --url <address>`.

The default datasources and Prometheus scrape targets address the default resource names (`prometheus`, `tempo`, `loki`,
`opentelemetry-collector`); an application that renames the resources supplies its own `datasources.yaml` and `prometheus.yml`.

`WithDataVolume` and `WithDataBindMount` persist the data of Grafana (`/var/lib/grafana`), Loki (`/loki`), Tempo (`/var/tempo`), and Prometheus (`/prometheus`); the Loki and Tempo configuration files must store data below those folders. Tempo reports ready through its HTTP port 3200 (`/ready`), so its configuration must keep the default `http_listen_port`.

## PostgreSQL server metrics

`AddPostgreSqlServerMetrics(builder, configure)` adds a PostgreSQL receiver configuration to the OpenTelemetry Collector of
the stack when the feature flag (`Aspire:Features:PostgreSqlServerMetrics` by default) is on, and passes the server host, user
and password to it as `POSTGRES_SERVER_METRICS_*` variables. The Collector configuration file and the server resource name stay
with the caller. It returns `false` and adds nothing when the flag is off.


## Package identity and availability

Package ID: `PandaBear.SharedKernel.Aspire.Hosting.Grafana`. C# namespaces: `Aspire.Hosting` (extensions, `GrafanaLgtmStackDefaults` and `GrafanaLgtmStackResourceNames`) and `Aspire.Hosting.ApplicationModel` (`GrafanaResource`, `LokiResource`, `PrometheusResource` and `TempoResource`). Assembly/project identity: `SharedKernel.Aspire.Hosting.Grafana`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
