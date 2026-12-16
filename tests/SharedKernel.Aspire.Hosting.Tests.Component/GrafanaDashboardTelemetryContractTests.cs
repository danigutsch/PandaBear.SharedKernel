using SharedKernel.Documentation;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests that every metric, label and span attribute a shipped Grafana dashboard queries is one the libraries emit.</summary>
public sealed class GrafanaDashboardTelemetryContractTests
{
    private static readonly string[] PlatformMetricPrefixes =
        ["otelcol_", "http_", "kestrel_", "dotnet_", "process_", "aspnetcore_", "db_client", "client_call"];

    private static readonly string[] PlatformLabels =
    [
        "le", "exporter", "exported_job", "otel_scope_name", "http_response_status_code",
        "db_client_connection_pool_name", "db_client_connection_state", "db_system_name",
    ];

    [Fact]
    public void The_emitted_names_come_from_the_telemetry_constants_of_the_libraries()
    {
        // Arrange
        // Act
        var emitted = EmittedTelemetryNames.Dotted;

        // Assert
        emitted.ShouldContain("sharedkernel.mediator.outcome");
        emitted.ShouldContain("sharedkernel.mediator.result.status");
        emitted.ShouldContain("sharedkernel.malware_scan.outcome");
        emitted.ShouldContain("sharedkernel.index_health.outcome");
        emitted.ShouldContain("sharedkernel.scheduling.polling.cycle.duration");
        emitted.ShouldNotContain("mediator.result");
    }

    [Fact]
    public void Every_package_metric_a_shipped_dashboard_queries_is_emitted_by_a_library()
    {
        // Arrange
        var queries = ShippedDashboardQueries.All().Where(query => query.DatasourceType == "prometheus");

        // Act
        var unknown = queries
            .SelectMany(query => ShippedDashboardQueries.Metrics(query.Expression).Select(name => (query.Owner, Name: name)))
            .Where(entry => !PlatformMetricPrefixes.Any(prefix => entry.Name.StartsWith(prefix, StringComparison.Ordinal))
                && !EmittedTelemetryNames.Prometheus.Contains(GrafanaDashboardContract.BaseMetricName(entry.Name)))
            .Select(entry => $"{entry.Owner}: {entry.Name}")
            .Distinct(StringComparer.Ordinal);

        // Assert
        string.Join('\n', unknown).ShouldBe(string.Empty);
    }

    [Fact]
    public void Every_label_a_shipped_dashboard_queries_is_emitted_by_a_library_or_added_by_the_platform()
    {
        // Arrange
        var queries = ShippedDashboardQueries.All().Where(query => query.DatasourceType == "prometheus");

        // Act
        var unknown = queries
            .SelectMany(query => ShippedDashboardQueries.Labels(query.Expression).Select(label => (query.Owner, Label: label)))
            .Where(entry => !PlatformLabels.Contains(entry.Label) && !EmittedTelemetryNames.Prometheus.Contains(entry.Label))
            .Select(entry => $"{entry.Owner}: {entry.Label}")
            .Distinct(StringComparer.Ordinal);

        // Assert
        string.Join('\n', unknown).ShouldBe(string.Empty);
    }

    [Fact]
    public void Every_span_attribute_a_shipped_dashboard_queries_is_emitted_by_a_library()
    {
        // Arrange
        var queries = ShippedDashboardQueries.All().Where(query => query.DatasourceType == "tempo");

        // Act
        var unknown = queries
            .SelectMany(query => ShippedDashboardQueries.SpanAttributes(query.Expression).Select(name => (query.Owner, Name: name)))
            .Where(entry => !EmittedTelemetryNames.Dotted.Contains(entry.Name))
            .Select(entry => $"{entry.Owner}: span.{entry.Name}")
            .Distinct(StringComparer.Ordinal);

        // Assert
        string.Join('\n', unknown).ShouldBe(string.Empty);
    }

    [Fact]
    public void The_shipped_dashboards_query_at_least_one_metric_label_and_span_attribute()
    {
        // Arrange
        var queries = ShippedDashboardQueries.All();

        // Act
        var metrics = queries.SelectMany(query => ShippedDashboardQueries.Metrics(query.Expression)).ToArray();
        var labels = queries.SelectMany(query => ShippedDashboardQueries.Labels(query.Expression)).ToArray();
        var attributes = queries.SelectMany(query => ShippedDashboardQueries.SpanAttributes(query.Expression)).ToArray();

        // Assert
        metrics.ShouldContain("sharedkernel_mediator_requests_total");
        labels.ShouldContain("sharedkernel_mediator_outcome");
        attributes.ShouldContain("sharedkernel.mediator.outcome");
    }
}
