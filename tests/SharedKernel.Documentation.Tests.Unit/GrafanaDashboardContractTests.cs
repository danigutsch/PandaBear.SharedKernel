namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Checks the static dashboard contract against a fictional venue operations dashboard.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DocumentationGenerationCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class GrafanaDashboardContractTests
{
    [Fact]
    public void Accepts_a_dashboard_that_follows_the_contract()
    {
        // Arrange
        var json = VenueDashboard.Json;

        // Act
        var violations = GrafanaDashboardContract.Check("venue-rooms", json);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Fact]
    public void Reports_every_broken_rule_with_the_dashboard_and_panel()
    {
        // Arrange
        const string json = """
            {
              "uid": "other",
              "panels": [
                { "id": 1, "type": "text", "title": "About", "options": { "content": "Purpose" } },
                {
                  "id": 1, "type": "timeseries", "title": "Door log", "verify": "sometimes",
                  "targets": [ { "expr": "sum by (user) (door_opens_total)", "refId": "A" } ]
                },
                { "id": 3, "type": "stat", "title": "No queries", "description": "x", "fieldConfig": { "defaults": { "unit": "s" } } }
              ]
            }
            """;

        // Act
        var violations = GrafanaDashboardContract.Check("venue-rooms", json);

        // Assert
        violations.ShouldBe(
        [
            "venue-rooms: uid differs from the file name",
            "venue-rooms: missing Audience",
            "venue-rooms: missing Decision",
            "venue-rooms: duplicate or missing panel ids",
            "venue-rooms/Door log: description",
            "venue-rooms/Door log: unit",
            "venue-rooms/Door log: verify mode",
            "venue-rooms/Door log: sum by (user) (door_opens_total)",
            "venue-rooms/No queries: targets",
        ]);
    }

    [Fact]
    public void Rejects_a_dashboard_without_panels_or_with_a_data_panel_first()
    {
        // Arrange
        const string empty = """{ "uid": "a", "panels": [] }""";
        const string dataFirst = """{ "uid": "a", "panels": [ { "id": 1, "type": "stat", "title": "x" } ] }""";

        // Act
        var emptyViolations = GrafanaDashboardContract.Check("a", empty);
        var dataFirstViolations = GrafanaDashboardContract.Check("a", dataFirst);

        // Assert
        emptyViolations.ShouldBe(["a: no panels"]);
        dataFirstViolations.ShouldBe(["a: first panel is not text"]);
    }

    [Fact]
    public void Extracts_metric_names_and_ignores_labels_functions_and_variables()
    {
        // Arrange
        const string expression =
            "histogram_quantile(0.95, sum by (le, venue) (rate(venue_wait_seconds_bucket{venue=~\"$venue\", room=\"a\"}[$__rate_interval]))) or vector(0)";

        // Act
        var names = GrafanaDashboardContract.MetricNames(expression);

        // Assert
        names.ShouldBe(["venue_wait_seconds_bucket"]);
    }

    [Theory]
    [InlineData("venue_wait_seconds_bucket", "venue_wait")]
    [InlineData("venue_doors_opened_total", "venue_doors_opened")]
    [InlineData("venue_wait_seconds_count", "venue_wait")]
    [InlineData("venue_rooms_open", "venue_rooms_open")]
    public void Reduces_a_series_name_to_the_instrument_name(string series, string expected)
    {
        // Arrange
        // Act
        var baseName = GrafanaDashboardContract.BaseMetricName(series);

        // Assert
        baseName.ShouldBe(expected);
    }

    [Fact]
    public void Lists_the_targets_with_their_datasource_and_expression()
    {
        // Arrange
        var json = VenueDashboard.Json;

        // Act
        var targets = GrafanaDashboardContract.Targets(json);

        // Assert
        targets.ShouldBe([("Open rooms", "prometheus", "sum by (venue) (venue_rooms_open{room=~\"a|b\"})")]);
    }
}
