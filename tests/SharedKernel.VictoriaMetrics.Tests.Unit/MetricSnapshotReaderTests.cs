using System.Net;
using SharedKernel.Results;
using SharedKernel.Testing.Http;

namespace SharedKernel.VictoriaMetrics.Tests.Unit;

/// <summary>Checks two independent native vectors and the site's signal identity through the public reader.</summary>
public sealed class MetricSnapshotReaderTests
{
    private static readonly Uri Origin = new("https://store.example.test");
    private static readonly Dictionary<string, string> Selectors = new(StringComparer.Ordinal) { ["health"] = "up{job=\"node\"}" };

    [Fact]
    public async Task Joins_the_original_labels_and_returns_the_source_sample_time()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricsResponses.Vector(MetricsResponses.Row("1"), MetricsResponses.Row("3", """{"job":"another"}""")));
        native.Enqueue(MetricsResponses.Vector(MetricsResponses.Row("128.25", """{"job":"node","observation_signal":"health"}""")));
        using var client = new HttpClient(native);

        // Act
        var result = await MetricSnapshotReader.Read(client, Origin, Selectors, TestContext.Current.CancellationToken);

        // Assert
        var samples = result.ShouldBeSuccess();
        samples["health"].ShouldBe(new MetricSample(1, 128.25));
        native.Requests.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("missing-value")]
    [InlineData("duplicate-value")]
    [InlineData("missing-timestamp")]
    [InlineData("duplicate-timestamp")]
    [InlineData("mismatched-labels")]
    [InlineData("nan")]
    [InlineData("infinity")]
    public async Task Withholds_missing_ambiguous_or_nonfinite_series(string scenario)
    {
        // Arrange
        var measurement = MetricsResponses.Row(scenario == "nan" ? "NaN" : "1");
        var timestamp = MetricsResponses.Row(scenario == "infinity" ? "+Inf" : "10");
        using var native = new TestHttpMessageHandler();
        native.Enqueue(scenario switch
        {
            "missing-value" => MetricsResponses.Vector(),
            "duplicate-value" => MetricsResponses.Vector(measurement, measurement),
            _ => MetricsResponses.Vector(measurement)
        });
        native.Enqueue(scenario switch
        {
            "missing-timestamp" => MetricsResponses.Vector(),
            "duplicate-timestamp" => MetricsResponses.Vector(timestamp, timestamp),
            "mismatched-labels" => MetricsResponses.Vector(MetricsResponses.Row("10", """{"observation_signal":"health","job":"elsewhere"}""")),
            _ => MetricsResponses.Vector(timestamp)
        });
        using var client = new HttpClient(native);

        // Act
        var result = await MetricSnapshotReader.Read(client, Origin, Selectors, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess()["health"].ShouldBeNull();
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized, ResultStatus.Forbidden)]
    [InlineData(true, HttpStatusCode.Forbidden, ResultStatus.Forbidden)]
    [InlineData(false, HttpStatusCode.ServiceUnavailable, ResultStatus.Unavailable)]
    [InlineData(true, HttpStatusCode.OK, ResultStatus.Unavailable)]
    public async Task Both_requests_redact_failed_native_responses(bool second, HttpStatusCode code, ResultStatus status)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        if (second)
        {
            native.Enqueue(MetricsResponses.Vector());
        }

        native.EnqueueJson(code, "sensitive answer to a private selector");
        using var client = new HttpClient(native);

        // Act
        var result = await MetricSnapshotReader.Read(client, Origin, Selectors, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(status);
        result.ErrorDetails!.Detail.ShouldNotContain("private", StringComparison.Ordinal);
        native.Requests.Count.ShouldBe(second ? 2 : 1);
    }

    [Theory]
    [InlineData("""{"status":"error","error":"private selector"}""")]
    [InlineData("""{"status":"success","data":{"resultType":"matrix","result":[]}}""")]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":{}}}""")]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[123]}}""")]
    [InlineData("""{"status":"success","status":"failure","data":{"resultType":"vector","result":[]}}""")]
    public async Task Refuses_non_vector_and_ambiguous_responses(string body)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.EnqueueJson(HttpStatusCode.OK, body);
        native.Enqueue(MetricsResponses.Vector());
        using var client = new HttpClient(native);

        // Act
        var result = await MetricSnapshotReader.Read(client, Origin, Selectors, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Unavailable);
        result.ErrorDetails!.Detail.ShouldNotContain("private", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bounds_the_native_response_before_parsing()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[2 * 1024 * 1024 + 1]) };
        using var native = new TestHttpMessageHandler(response);
        using var client = new HttpClient(native);

        // Act
        var result = await MetricSnapshotReader.Read(client, Origin, Selectors, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Unavailable);
        native.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Reports_a_rejected_oversize_native_query_without_disclosing_the_expression()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.EnqueueJson(HttpStatusCode.RequestUriTooLong, "private selector");
        using var client = new HttpClient(native);
        var selectors = new Dictionary<string, string>(StringComparer.Ordinal) { ["health"] = new string('x', 100_000) };

        // Act
        var result = await MetricSnapshotReader.Read(client, Origin, selectors, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Unavailable);
        result.ErrorDetails!.Detail.ShouldBe("The metrics query could not be completed.");
    }

    [Fact]
    public async Task Honors_preexisting_cancellation_before_sending_a_query()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        using var client = new HttpClient(native);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        // Act
        Func<Task> read = async () => await MetricSnapshotReader.Read(client, Origin, Selectors, cancellation.Token);

        // Assert
        await read.ShouldThrowAssignableTo<OperationCanceledException>();

        native.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Uses_each_named_selector_and_queries_its_timestamp_at_the_same_reviewed_endpoint()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricsResponses.Vector());
        native.Enqueue(MetricsResponses.Vector());
        using var client = new HttpClient(native);
        var origin = new Uri("https://store.example.test/tenant/3/");
        var selectors = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["up"] = "up",
            ["memory"] = "free_bytes"
        };

        // Act
        var result = await MetricSnapshotReader.Read(client, origin, selectors, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess().Count.ShouldBe(2);
        var requests = native.Requests.Select(request => Uri.UnescapeDataString(request.PathAndQuery)).ToArray();
        requests.ShouldBe([
            """/tenant/3/api/v1/query?query=label_set(free_bytes, "observation_signal", "memory") or label_set(up, "observation_signal", "up")""",
            """/tenant/3/api/v1/query?query=label_set(timestamp(free_bytes) keep_metric_names, "observation_signal", "memory") or label_set(timestamp(up) keep_metric_names, "observation_signal", "up")"""
        ]);
    }

    [Theory]
    [InlineData("https://user@store.example.test/", "health")]
    [InlineData("https://store.example.test/?unreviewed=true", "health")]
    [InlineData("https://store.example.test/#fragment", "health")]
    [InlineData("file:///example", "health")]
    [InlineData("relative", "health")]
    [InlineData("https://store.example.test/", "invalid-label")]
    public async Task Refuses_invalid_selector_names_and_endpoints_before_any_query(string address, string name)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        using var client = new HttpClient(native);

        // Act
        var result = await MetricSnapshotReader.Read(client, new Uri(address, UriKind.RelativeOrAbsolute),
            new Dictionary<string, string>(StringComparer.Ordinal) { [name] = "up" }, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        native.Requests.ShouldBeEmpty();
    }
}
