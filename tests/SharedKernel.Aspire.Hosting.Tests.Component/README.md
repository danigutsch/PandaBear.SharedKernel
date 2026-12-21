# SharedKernel.Aspire.Hosting.Tests.Component

Tests for `SharedKernel.Aspire.Hosting` and its `.ClamAv`, `.EntityFrameworkCore`, `.SeaweedFs`, `.Sqlite`, `.Grafana`, `.LiteLlm` and `.Umami` integrations.

## Scope

The tests build an Aspire application model in process and read the annotations of the resources. They never start the
application, so they need no container runtime. Umami website set-up is tested against a fake Umami here; the end-to-end test with
real containers is in [SharedKernel.Aspire.Hosting.Umami.Tests.Integration](../SharedKernel.Aspire.Hosting.Umami.Tests.Integration/README.md).

The shipped Grafana dashboards are checked against the telemetry constants of the emitting libraries, which this project
references for that purpose only (`GrafanaDashboardTelemetryContractTests`).

## See Also

- [tests/README.md](../README.md)
