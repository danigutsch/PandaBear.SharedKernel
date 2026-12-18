using System.Net;

namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Answers the Grafana API routes that the query verifier calls, for one fictional dashboard, and records every request path.</summary>
internal sealed class FakeGrafana : HttpMessageHandler
{
    /// <summary>The address the tests use for the fake Grafana.</summary>
    public static readonly Uri Address = new("http://127.0.0.1:3000");

    private readonly bool _provisioned;
    private readonly int _series;
    private readonly string _mode;
    private readonly string _datasourceType;
    private readonly bool _failQueries;
    private readonly string? _expression;

    /// <summary>Creates the fake with the state it answers with.</summary>
    public FakeGrafana(bool provisioned, int series, string mode = "data", string datasourceType = "prometheus", bool failQueries = false, string? expression = null)
    {
        _provisioned = provisioned;
        _series = series;
        _mode = mode;
        _datasourceType = datasourceType;
        _failQueries = failQueries;
        _expression = expression;
        Client = new HttpClient(this);
    }

    /// <summary>Gets a client that sends its requests to this fake.</summary>
    public HttpClient Client { get; }

    /// <summary>Gets the path and query of every request received.</summary>
    public List<string> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.PathAndQuery;
        Requests.Add(path);
        if (path.StartsWith("/api/search", StringComparison.Ordinal))
        {
            return await Json("""[{"uid":"venue-rooms"}]""");
        }

        if (path.StartsWith("/api/dashboards/uid/", StringComparison.Ordinal))
        {
            var dashboard = VenueDashboard.Json
                .Replace("idle-ok", _mode, StringComparison.Ordinal)
                .Replace("\"prometheus\"", $"\"{_datasourceType}\"", StringComparison.Ordinal)
                .Replace("sum by (venue) (venue_rooms_open{room=~\\\"a|b\\\"})", _expression ?? "sum by (venue) (venue_rooms_open{room=~\\\"a|b\\\"})", StringComparison.Ordinal);
            return await Json("{\"dashboard\":" + dashboard + ",\"meta\":{\"provisioned\":" + (_provisioned ? "true" : "false") + "}}");
        }

        if (_failQueries)
        {
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        }

        var result = string.Join(',', Enumerable.Repeat("{}", _series));
        return await Json(_datasourceType == "tempo"
            ? "{\"traces\":[" + result + "]}"
            : "{\"status\":\"success\",\"data\":{\"result\":[" + result + "]}}");
    }

    private static Task<HttpResponseMessage> Json(string body) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
}
