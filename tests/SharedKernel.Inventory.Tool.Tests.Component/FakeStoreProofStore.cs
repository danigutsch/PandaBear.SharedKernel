using System.Net;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Prometheus-compatible store that answers instant queries from a table and can require a bearer credential.</summary>
internal sealed class FakeStoreProofStore
{
    /// <summary>The host name that the declarations use for the store.</summary>
    public const string Host = "metrics.test";

    /// <summary>The bearer credential that the store accepts when it requires one.</summary>
    public const string Bearer = "store-bearer-value";

    private readonly Dictionary<string, string> answers = new(StringComparer.Ordinal);

    /// <summary>Gets the requests that reached the store: the method, the query expression and the Authorization header.</summary>
    public List<(string Method, string Query, string? Authorization)> Requests { get; } = [];

    /// <summary>Gets or sets a value indicating whether the store refuses a request that lacks the right bearer credential.</summary>
    public bool RequireBearer { get; set; }

    /// <summary>Gets or sets a value indicating whether the store does not answer.</summary>
    public bool Down { get; set; }

    /// <summary>Makes the store answer an instant vector with one series per value.</summary>
    public void Vector(string query, params string[] values)
    {
        var rows = string.Join(',', values.Select(static value => "{\"metric\":{\"instance\":\"x\"},\"value\":[1700000000,\"" + value + "\"]}"));
        Raw(query, "{\"status\":\"success\",\"data\":{\"resultType\":\"vector\",\"result\":[" + rows + "]}}");
    }

    /// <summary>Makes the store answer the body verbatim.</summary>
    public void Raw(string query, string body) => answers[query] = body;

    /// <summary>Answers one request.</summary>
    public HttpResponseMessage Handle(HttpRequestMessage request)
    {
        var query = Uri.UnescapeDataString(request.RequestUri!.Query.TrimStart('?').Split('&').First(static pair => pair.StartsWith("query=", StringComparison.Ordinal))["query=".Length..]);
        Requests.Add((request.Method.Method, query, request.Headers.Authorization?.ToString()));
        if (Down)
        {
            throw new HttpRequestException("connection refused");
        }

        if (RequireBearer && request.Headers.Authorization?.ToString() != "Bearer " + Bearer)
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        var body = answers.GetValueOrDefault(query) ?? """{"status":"success","data":{"resultType":"vector","result":[]}}""";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
