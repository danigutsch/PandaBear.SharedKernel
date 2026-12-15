# SharedKernel.Aspire.Hosting.Grafana

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Aspire hosting integration for a local Grafana LGTM observability stack.

## Usage

```csharp
builder.AddGrafanaLgtmStack(configurationRoot: "observability");
```

The stack adds Grafana, Loki, Tempo, Prometheus, and an OpenTelemetry Collector gateway that applies a shared privacy
configuration before it forwards the telemetry of the AppHost. `configurationRoot` holds the `grafana`, `loki`,
`otel-collector` (`privacy.yaml` and `config.yaml`), `prometheus`, and `tempo` configuration. Each resource is also available on
its own, for example `AddGrafana`, `AddLoki`, and `AddOpenTelemetryCollectorGateway`. The images are pinned by tag and digest.

`WithDataVolume` and `WithDataBindMount` persist the data of Grafana (`/var/lib/grafana`), Loki (`/loki`), Tempo (`/var/tempo`), and Prometheus (`/prometheus`); the Loki and Tempo configuration files must store data below those folders. Tempo reports ready through its HTTP port 3200 (`/ready`), so its configuration must keep the default `http_listen_port`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Aspire.Hosting.Grafana`. C# namespaces: `Aspire.Hosting` (extensions, `GrafanaLgtmStackDefaults` and `GrafanaLgtmStackResourceNames`) and `Aspire.Hosting.ApplicationModel` (`GrafanaResource`, `LokiResource`, `PrometheusResource` and `TempoResource`). Assembly/project identity: `SharedKernel.Aspire.Hosting.Grafana`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
