using System.Net;
using System.Text.Json;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs each database inspection view through its site-aware operator command.</summary>
public sealed class MetricInspectionTests
{
    private const string Vector = """{"resultType":"vector","result":[{"metric":{"__name__":"depth","stage":"blue"},"value":[12,"7"]}]}""";
    private const string Matrix = """{"resultType":"matrix","result":[{"metric":{"__name__":"depth"},"values":[[1,"3"],[2,"-Inf"],[3,"+Inf"],[4,"1"]]}]}""";
    private const string Alerts = """{"result":[{"metric":{"alertstate":"pending","alertname":"Unmapped"}},{"metric":{"alertstate":"firing","alertname":"QueueBacklog","zone":"blue"}}]}""";
    private const string Counts = """{"totalSeries":12,"totalLabelValuePairs":15,"seriesCountByMetricName":[{"name":"depth","value":4}],"seriesCountByFocusLabelValue":[{"name":"warehouse","value":6}],"seriesCountByLabelName":[]}""";

    [Theory]
    [InlineData("query depth --step 1h", "/api/v1/query", Vector, "depth{stage=\"blue\"}")]
    [InlineData("range depth --start 0", "/api/v1/query_range", Matrix, "4 points  first=3  last=1  min=-Inf  max=+Inf")]
    [InlineData("names --contains dep --match depth", "/api/v1/label/__name__/values", "[\"depth\",\"other\"]", "(1 names)")]
    [InlineData("labels --match depth", "/api/v1/labels", "[\"job\"]", "(1 names)")]
    [InlineData("labels stage", "/api/v1/label/stage/values", "[\"blue\"]", "blue")]
    [InlineData("series depth", "/api/v1/series", "[{\"__name__\":\"depth\"},{}]", "(2 series)")]
    [InlineData("cardinality --top 4 --label job", "/api/v1/status/tsdb", Counts, "series by job:")]
    [InlineData("query missing", "/api/v1/query", "{\"result\":[]}", "empty is not proof of absence")]
    [InlineData("range missing --start -6h", "/api/v1/query_range", "{\"result\":[]}", "(no series)")]
    public async Task Each_operator_query_uses_the_declared_store_and_native_read_route(string command, string path, string data, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply(data));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, command.Split(' '));

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        var request = native.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Message.RequestUri!.Host.ShouldBe("192.0.2.83");
        request.Message.RequestUri.Port.ShouldBe(8431);
        request.Message.RequestUri.AbsolutePath.ShouldBe(path);
    }

    [Theory]
    [InlineData("query depth", Vector, JsonValueKind.Array)]
    [InlineData("range depth --start 0 --end 5 --step 1s", Matrix, JsonValueKind.Array)]
    [InlineData("names --contains dep", "[\"depth\",\"unrelated\"]", JsonValueKind.Array)]
    [InlineData("labels", "[\"zone\"]", JsonValueKind.Array)]
    [InlineData("series depth", "[{}]", JsonValueKind.Array)]
    [InlineData("cardinality", Counts, JsonValueKind.Object)]
    [InlineData("alerts", Alerts, JsonValueKind.Array)]
    public async Task Raw_JSON_retains_native_results_and_the_same_name_filter(string command, string data, JsonValueKind kind)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply(data));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, [.. command.Split(' '), "--json"]);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        using var doc = JsonDocument.Parse(result.Output);
        doc.RootElement.ValueKind.ShouldBe(kind);
        result.Output.ShouldNotContain("unrelated", StringComparison.Ordinal);
        native.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("1", false)]
    [InlineData("0", true)]
    [InlineData("absent", true)]
    [InlineData("refused", true)]
    public async Task Alert_state_comes_from_remote_written_series_and_independent_evaluator_liveness(string health, bool note)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply(Alerts));
        native.Enqueue(health == "refused" ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : MetricInspectionFixture.Reply(health == "absent" ? "{\"result\":[]}" : Vector.Replace("\"7\"", "\"" + health + "\"", StringComparison.Ordinal)));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["alerts", "--step", "1h"]);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.Contains("NOTE", StringComparison.Ordinal).ShouldBe(note);
        result.Output.ShouldContain("QueueBacklog", StringComparison.Ordinal);
        result.Output.ShouldContain("The workshop queue is growing.", StringComparison.Ordinal);
        result.Output.ShouldContain("NOT in example-rules/", StringComparison.Ordinal);
        native.Requests.Select(x => Uri.UnescapeDataString(x.PathAndQuery)).ShouldBe(["/api/v1/query?query=ALERTS&step=1h", "/api/v1/query?query=up{job=\"warehouse-evaluator\"}"]);
    }

    [Theory]
    [InlineData("""{"result":[null]}""")]
    [InlineData("""{"result":[{"value":[12,"unknown"]}]}""")]
    [InlineData("""{"result":[{"value":[12,"NaN"]}]}""")]
    [InlineData("""{"result":[{"value":[12,"2"]}]}""")]
    public async Task An_unreadable_evaluator_keeps_the_observed_alerts_and_marks_their_freshness_unknown(string health)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply(Alerts));
        native.Enqueue(MetricInspectionFixture.Reply(health));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["alerts"]);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain("no unambiguous liveness reading", StringComparison.Ordinal);
        result.Output.ShouldContain("QueueBacklog", StringComparison.Ordinal);
        result.Output.ShouldNotContain("is DOWN", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_alert_list_reports_whether_the_evaluator_is_down()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply("""{"result":[]}"""));
        native.Enqueue(MetricInspectionFixture.Reply("""{"result":[{"value":[12,"0.0"]}]}"""));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["alerts"]);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain("The evaluator is DOWN", StringComparison.Ordinal);
        result.Output.ShouldContain("no ALERTS series", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "QueueBacklog", "severity: warning")]
    [InlineData(true, "QueueBacklog", "warehouse.yml")]
    [InlineData(true, "missing", "[]")]
    public async Task Rules_use_the_mounted_directory_without_an_HTTP_request(bool raw, string filter, string expected)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();

        // Act
        var result = await MetricInspectionFixture.Invoke(native, raw ? ["rules", "--name", filter, "--json"] : ["rules", "--name", filter]);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        native.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https://metrics.test/gateway/", 0, 1)]
    [InlineData("no-absolute-origin", 2, 0)]
    public async Task The_operator_endpoint_override_is_parsed_before_opening_a_native_read(string endpoint, int expected, int count)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply("[]"));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["labels", "--endpoint", endpoint]);

        // Assert
        result.Exit.ShouldBe(expected, result.Error);
        native.Requests.Count.ShouldBe(count);
        if (count > 0)
        {
            native.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/gateway/api/v1/labels");
        }
    }

    [Theory]
    [InlineData("series", "{}")]
    [InlineData("cardinality", "[]")]
    [InlineData("cardinality", "{}")]
    public async Task A_malformed_HTTP_success_is_unproven_in_machine_readable_output(string view, string shape)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply(shape));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, view == "series" ? [view, "depth", "--json"] : [view, "--json"]);

        // Assert
        result.Exit.ShouldBe(2, result.Output);
        result.Error.ShouldContain("UNPROVEN", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(422, "REJECTED")]
    [InlineData(403, "REJECTED")]
    [InlineData(503, "UNPROVEN")]
    [InlineData(200, "UNPROVEN")]
    public async Task The_process_distinguishes_a_refused_read_from_an_unproven_one(int code, string expected)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent("private-response") });

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["query", "depth"]);

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain(expected, StringComparison.Ordinal);
        result.Error.ShouldContain("depth", StringComparison.Ordinal);
        result.Error.ShouldNotContain("private-response", StringComparison.Ordinal);
    }
}
