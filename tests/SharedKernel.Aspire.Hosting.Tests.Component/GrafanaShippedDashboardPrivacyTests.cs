using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using SharedKernel.Documentation;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the privacy and bounded-dimension rules of the shipped Grafana dashboards.</summary>
public sealed partial class GrafanaShippedDashboardPrivacyTests
{
    private static readonly string[] SensitiveFragments = ["server_address", "server_port", "db_namespace", "table", "tenant", "trace_id", "schema", "index_name"];

    [Fact]
    public void Default_log_rows_use_only_bounded_severity_and_validated_trace_metadata()
    {
        // Arrange
        var projection = """
            | detected_level=~"(?i)warn|warning|error|critical|fatal"
            | keep detected_level, trace_id
            | label_format trace_id=`{{ if and .trace_id (eq (count "(?i)^[0-9a-f]{32}$" .trace_id) 1) }}{{ .trace_id }}{{ end }}`
            | line_format `{{ .detected_level }}`
            | __error__=""
            """;
        var expectedProjection = string.Join(' ', projection.Split('\n', StringSplitOptions.TrimEntries));
        using var dashboard = JsonDocument.Parse(GrafanaDashboardCatalog.ReadJson("logs"));
        var rowQueries = dashboard.RootElement.GetProperty("panels").EnumerateArray()
            .Where(panel => panel.GetProperty("type").GetString() == "logs")
            .SelectMany(panel => panel.GetProperty("targets").EnumerateArray().Select(target => (
                Title: panel.GetProperty("title").GetString(),
                Query: target.GetProperty("expr").GetString())))
            .ToArray();

        // Act
        var unprojected = rowQueries
            .Where(row => row.Query?.EndsWith(expectedProjection, StringComparison.Ordinal) != true)
            .Select(row => row.Title)
            .ToArray();

        // Assert
        rowQueries.ShouldNotBeEmpty();
        unprojected.ShouldBeEmpty();
    }

    [Fact]
    public void Loki_queries_filter_structured_metadata_after_the_stream_selector_without_case_sensitivity()
    {
        // Arrange
        var lokiTargets = GrafanaDashboardCatalog.Dashboards
            .SelectMany(dashboard => GrafanaDashboardContract.Targets(GrafanaDashboardCatalog.ReadJson(dashboard.Uid))
                .Where(target => target.DatasourceType == "loki")
                .Select(target => (Owner: $"{dashboard.Uid}/{target.Panel}", target.Expression)))
            .ToArray();

        // Act
        var violations = new List<string>();
        foreach (var (owner, expression) in lokiTargets.Where(target => target.Expression.Contains("detected_level", StringComparison.Ordinal)))
        {
            violations.AddRange(StreamSelector().Matches(expression)
                .Where(selector => selector.Groups["body"].Value.Contains("detected_level", StringComparison.Ordinal))
                .Select(_ => $"{owner}: detected_level inside the stream selector"));
            violations.AddRange(LevelFilter().Matches(expression)
                .Where(filter => !filter.Groups["pattern"].Value.StartsWith("(?i)", StringComparison.Ordinal))
                .Select(_ => $"{owner}: detected_level filter is case-sensitive"));
        }

        // Assert
        lokiTargets.ShouldNotBeEmpty();
        string.Join('\n', violations).ShouldBe(string.Empty);
    }

    [Fact]
    public void Every_data_panel_declares_a_verify_mode()
    {
        // Arrange
        var panels = GrafanaDashboardCatalog.Dashboards
            .SelectMany(dashboard => JsonElement.Parse(GrafanaDashboardCatalog.ReadJson(dashboard.Uid)).GetProperty("panels").EnumerateArray()
                .Where(panel => panel.GetProperty("type").GetString() is not ("row" or "text"))
                .Select(panel => (dashboard.Uid, Panel: panel)))
            .ToArray();

        // Act
        var violations = panels
            .Where(entry => !entry.Panel.TryGetProperty("verify", out var mode) || mode.GetString() is not ("data" or "idle-ok"))
            .Select(entry => $"{entry.Uid}/{entry.Panel.GetProperty("title").GetString()}");

        // Assert
        string.Join('\n', violations).ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("postgresql-observability")]
    [InlineData("npgsql-client-pools")]
    public void PostgreSql_dashboards_group_by_no_sensitive_dimension(string uid)
    {
        // Arrange
        var expressions = GrafanaDashboardContract.Targets(GrafanaDashboardCatalog.ReadJson(uid)).Select(target => target.Expression).ToArray();

        // Act
        var violations = expressions
            .SelectMany(expression => SensitiveFragments
                .Where(fragment => expression.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                .Select(fragment => $"{expression}: {fragment}"));

        // Assert
        expressions.ShouldNotBeEmpty();
        string.Join('\n', violations).ShouldBe(string.Empty);
    }

    [Fact]
    public void The_pool_dashboard_queries_only_pool_usage_and_command_latency()
    {
        // Arrange
        var expressions = GrafanaDashboardContract.Targets(GrafanaDashboardCatalog.ReadJson("npgsql-client-pools")).Select(target => target.Expression).ToArray();

        // Act
        var metrics = expressions.SelectMany(GrafanaDashboardContract.MetricNames).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        // Assert
        metrics.ShouldBe(["db_client_connection_count", "db_client_connection_max", "db_client_operation_duration_seconds_bucket"]);
        expressions.Where(expression => !expression.Contains("db_client_connection_pool_name", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("event-store", "Append conflicts", "sharedkernel_event_sourcing_append_conflicts_total")]
    [InlineData("polling-liveness", "Completed cycles in 30 hours", "sharedkernel_scheduling_polling_cycle_duration_seconds_count")]
    public void Panels_query_the_pinned_package_metric(string uid, string title, string series)
    {
        // Arrange
        var targets = GrafanaDashboardContract.Targets(GrafanaDashboardCatalog.ReadJson(uid));

        // Act
        var expression = targets.ShouldHaveSingleItem(target => target.Panel == title).Expression;

        // Assert
        GrafanaDashboardContract.MetricNames(expression).ShouldContain(series);
    }

    [Theory]
    [InlineData("Mediator spans", "SharedKernel.Mediator")]
    [InlineData("Failed mediator results", "SharedKernel.Mediator")]
    [InlineData("Malware scan spans", "SharedKernel.MalwareScanning.ClamAv")]
    [InlineData("Object storage spans", "SharedKernel.ObjectStorage.S3")]
    public void Scoped_trace_panels_display_only_bounded_span_fields_of_one_activity_source(string title, string activitySource)
    {
        // Arrange
        using var dashboard = JsonDocument.Parse(GrafanaDashboardCatalog.ReadJson("traces"));

        // Act
        var panel = dashboard.RootElement.GetProperty("panels").EnumerateArray()
            .Where(item => item.GetProperty("title").GetString() == title)
            .ShouldHaveSingleItem();
        var transformation = panel.GetProperty("transformations").EnumerateArray().ShouldHaveSingleItem();
        var target = panel.GetProperty("targets").EnumerateArray().ShouldHaveSingleItem();
        var fields = transformation.GetProperty("options").GetProperty("include").GetProperty("names")
            .EnumerateArray().Select(static field => field.GetString()).ToArray();

        // Assert
        transformation.GetProperty("id").GetString().ShouldBe("filterFieldsByName");
        target.GetProperty("tableType").GetString().ShouldBe("spans");
        target.GetProperty("query").GetString()!.StartsWith($"{{ instrumentation:name = \"{activitySource}\"", StringComparison.Ordinal).ShouldBeTrue();
        fields.ShouldContain("name");
        fields.ShouldNotContain("trace_id");
    }

    [Fact]
    public void The_polling_dashboard_selects_workers_through_a_variable_and_names_none()
    {
        // Arrange
        using var dashboard = JsonDocument.Parse(GrafanaDashboardCatalog.ReadJson("polling-liveness"));

        // Act
        var variable = dashboard.RootElement.GetProperty("templating").GetProperty("list").EnumerateArray().ShouldHaveSingleItem();
        var expressions = GrafanaDashboardContract.Targets(GrafanaDashboardCatalog.ReadJson("polling-liveness")).Select(target => target.Expression);

        // Assert
        variable.GetProperty("name").GetString().ShouldBe("service");
        variable.GetProperty("includeAll").GetBoolean().ShouldBeTrue();
        expressions.Where(expression => !expression.Contains("sharedkernel_scheduling_service_name=~\"$service\"", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [GeneratedRegex("""(?<!\{)\{(?<body>\s*(?=[a-zA-Z_][a-zA-Z0-9_]*\s*(?:=~|!~|!=|=))(?:"(?:\\.|[^"\\])*"|`[^`]*`|[^"`{}|])*)\}(?!\})""", RegexOptions.CultureInvariant)]
    private static partial Regex StreamSelector();

    [GeneratedRegex(@"detected_level\s*=~\s*""(?<pattern>[^""]*)""", RegexOptions.CultureInvariant)]
    private static partial Regex LevelFilter();
}
