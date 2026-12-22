using System.Net;
using System.Text;
using SharedKernel.Results;
using SharedKernel.Testing.Http;

namespace SharedKernel.VictoriaMetrics.Tests.Unit;

/// <summary>Checks fixed read routes, encoded selectors, native refusal and unavailable transport.</summary>
public sealed class MetricQueryTests
{
    private static readonly Uri Origin = new("https://store.example/site/green/");

    [Theory]
    [InlineData("instant", "/site/green/api/v1/query?query=depth%2B1")]
    [InlineData("window", "/site/green/api/v1/query?query=depth&step=1h")]
    [InlineData("range", "/site/green/api/v1/query_range?query=depth&start=-3h&end=now&step=1m")]
    [InlineData("labels", "/site/green/api/v1/labels")]
    [InlineData("discovery", "/site/green/api/v1/labels?match%5B%5D=depth")]
    [InlineData("values", "/site/green/api/v1/label/a%2Fb%3Fkey/values?match%5B%5D=depth")]
    [InlineData("series", "/site/green/api/v1/series?match%5B%5D=depth")]
    [InlineData("counts", "/site/green/api/v1/status/tsdb?topN=4&focusLabel=job")]
    public async Task Each_operation_reads_its_own_route(string operation, string expected)
    {
        // Arrange
        var query = operation switch
        {
            "instant" => MetricQuery.Instant("depth+1"),
            "window" => MetricQuery.Instant("depth", "1h"),
            "range" => MetricQuery.Range("depth", "-3h", "now", "1m"),
            "labels" => MetricQuery.Labels(),
            "discovery" => MetricQuery.Labels("depth"),
            "values" => MetricQuery.LabelValues("a/b?key", "depth"),
            "series" => MetricQuery.Series("depth"),
            _ => MetricQuery.Cardinality(4, "job")
        };
        using var native = new TestHttpMessageHandler();
        native.Enqueue(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"status":"success","data":[9]}""", Encoding.UTF8, "application/json") });
        using var client = new HttpClient(native);

        // Act
        var result = await query.Read(client, Origin, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess()[0].GetInt32().ShouldBe(9);
        var request = native.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.PathAndQuery.ShouldBe(expected);
    }

    [Theory]
    [InlineData("", 401, ResultStatus.Forbidden)]
    [InlineData("", 403, ResultStatus.Forbidden)]
    [InlineData("private-body", 422, ResultStatus.Invalid)]
    [InlineData("", 503, ResultStatus.Unavailable)]
    [InlineData("private-body", 200, ResultStatus.Unavailable)]
    [InlineData("[]", 200, ResultStatus.Unavailable)]
    [InlineData("{}", 200, ResultStatus.Unavailable)]
    [InlineData("{\"status\":true}", 200, ResultStatus.Unavailable)]
    [InlineData("{\"status\":\"error\"}", 200, ResultStatus.Unavailable)]
    [InlineData("{\"status\":\"success\"}", 200, ResultStatus.Unavailable)]
    public async Task Failure_status_and_payload_remain_distinguishable_without_echoing_native_bodies(string payload, int http, ResultStatus expected)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(new HttpResponseMessage((HttpStatusCode)http) { Content = new StringContent(payload) });
        using var client = new HttpClient(native);

        // Act
        var result = await MetricQuery.Series("depth").Read(client, Origin, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(expected);
        result.ErrorDetails!.Detail.ShouldNotContain("private-body", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bounded_payloads_and_dead_connections_return_unavailable()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[2 * 1024 * 1024 + 1]) });
        using var client = new HttpClient(native);

        // Act
        var query = MetricQuery.Labels();
        var nativeResult = await query.Read(client, Origin, TestContext.Current.CancellationToken);

        // Assert
        nativeResult.Status.ShouldBe(ResultStatus.Unavailable);
        using var refused = new HttpClient(TestHttpMessageHandler.FromException(new HttpRequestException("private-body")));
        var refusedResult = await query.Read(refused, Origin, TestContext.Current.CancellationToken);
        refusedResult.Status.ShouldBe(ResultStatus.Unavailable);
        using var timeout = new HttpClient(TestHttpMessageHandler.FromException(new TaskCanceledException("private-body")));
        var timeoutResult = await query.Read(timeout, Origin, TestContext.Current.CancellationToken);
        timeoutResult.Status.ShouldBe(ResultStatus.Unavailable);
    }

    [Theory]
    [InlineData("file:///store")]
    [InlineData("https://reader@store.example/")]
    [InlineData("https://store.example/?token=private")]
    [InlineData("https://store.example/#part")]
    public async Task Invalid_origin_and_ambiguous_label_segments_never_send_a_read(string address)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        using var client = new HttpClient(native);

        // Act
        var result = await MetricQuery.Labels().Read(client, new Uri(address), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        Action create = () => MetricQuery.LabelValues("..");
        create.ShouldThrow<ArgumentException>();
        native.Requests.ShouldBeEmpty();
    }
}
