using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// Serves the combined commit statuses of one Forgejo repository from memory, two a page as an instance with a low
/// <c>max_response_items</c> does. Every other request returns 404 and is recorded.
/// </summary>
internal sealed class FakeForgejoCommitStatuses : HttpMessageHandler
{
    /// <summary>The address of the instance.</summary>
    public const string Server = "https://forge.example";

    /// <summary>The repository that the fake serves.</summary>
    public const string Repository = "team/app";

    private const int PageSize = 2;

    private readonly Dictionary<string, List<(string Context, string State)>> _statuses = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the status code that every request answers instead of a status list.</summary>
    public HttpStatusCode? Failure { get; set; }

    /// <summary>Gets or sets the body that every request answers instead of a status list.</summary>
    public string? Body { get; set; }

    /// <summary>Gets the path and query of every request, in arrival order.</summary>
    public List<string> Requests { get; } = [];

    /// <summary>Gets the <c>Authorization</c> header of every request, in arrival order.</summary>
    public List<string?> Authorizations { get; } = [];

    /// <summary>Records the latest <paramref name="state"/> of <paramref name="context"/> on <paramref name="commit"/>.</summary>
    public void Add(string commit, string context, string state)
    {
        if (!_statuses.TryGetValue(commit, out var statuses))
        {
            _statuses[commit] = statuses = [];
        }

        statuses.Add((context, state));
    }

    /// <summary>Returns the path and query of the request for <paramref name="page"/> of the statuses of <paramref name="commit"/>.</summary>
    public static string PageOf(string commit, int page) =>
        string.Create(CultureInfo.InvariantCulture, $"/api/v1/repos/{Repository}/commits/{commit}/status?limit=50&page={page}");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uri = request.RequestUri!;
        Requests.Add(uri.PathAndQuery);
        Authorizations.Add(request.Headers.Authorization?.ToString());
        return Task.FromResult(Answer(uri));
    }

    private HttpResponseMessage Answer(Uri uri)
    {
        if (Failure is { } failure)
        {
            return new HttpResponseMessage(failure);
        }

        if (Body is not null)
        {
            return Json(Body);
        }

        string[] segments = uri.AbsolutePath.Split('/');
        if (uri.GetLeftPart(UriPartial.Authority) != Server || segments is not ["", "api", "v1", "repos", "team", "app", "commits", var commit, "status"])
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        var page = int.Parse(System.Web.HttpUtility.ParseQueryString(uri.Query)["page"]!, CultureInfo.InvariantCulture);
        var all = _statuses.GetValueOrDefault(commit, []);
        var items = all.Skip((page - 1) * PageSize).Take(PageSize)
            .Select(static status => (JsonNode)new JsonObject { ["id"] = 1, ["status"] = status.State, ["context"] = status.Context, ["description"] = "" })
            .ToArray();

        // WHY: Forgejo answers a commit without statuses, and a page after the last, with "statuses": null and no total.
        var response = Json(new JsonObject
        {
            ["state"] = items.Length == 0 ? "" : "pending",
            ["sha"] = items.Length == 0 ? "" : commit,
            ["total_count"] = items.Length,
            ["statuses"] = items.Length == 0 ? null : new JsonArray(items),
        }.ToJsonString());
        if (items.Length > 0)
        {
            response.Headers.Add("X-Total-Count", all.Count.ToString(CultureInfo.InvariantCulture));
        }

        return response;
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
