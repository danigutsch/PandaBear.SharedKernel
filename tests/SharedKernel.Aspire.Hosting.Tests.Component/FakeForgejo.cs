using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Answers the Forgejo 17 routes that seeding uses for one repository, <c>owner/sample</c>, and records every request.</summary>
internal sealed class FakeForgejo : HttpMessageHandler
{
    /// <summary>The access token it issues, which must never reach a log.</summary>
    internal const string Token = "token-secret";

    /// <summary>Gets the requests as <c>METHOD path</c>, followed by the impersonated account when there is one.</summary>
    internal List<string> Requests { get; } = [];

    /// <summary>Gets the body of each request by its entry in <see cref="Requests"/>; the last one wins.</summary>
    internal Dictionary<string, string> Bodies { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets a value indicating whether the repository exists.</summary>
    internal bool RepositoryExists { get; set; }

    /// <summary>Gets or sets a value indicating whether the repository has no commit.</summary>
    internal bool RepositoryIsEmpty { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether issued tokens are still accepted.</summary>
    internal bool AcceptsTokens { get; set; } = true;

    /// <summary>Gets the titles of the issues, in the order of their numbers.</summary>
    internal List<string> Issues { get; } = [];

    /// <summary>Gets the names of the labels, in the order of their ids.</summary>
    internal List<string> Labels { get; } = [];

    /// <summary>Gets the address and secret of each webhook by its id.</summary>
    internal Dictionary<int, (string Address, string Secret)> Webhooks { get; } = [];

    /// <summary>Gets the largest number of requests that were in progress at the same time.</summary>
    internal int MostRequestsAtOnce { get; private set; }

    /// <summary>Gets or sets the request that is answered with status 500.</summary>
    internal string? FailingRequest { get; set; }

    private int _requestsInProgress;

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var entry = $"{request.Method} {request.RequestUri!.AbsolutePath["/api/v1".Length..]}";
        if (request.Headers.TryGetValues("Sudo", out var accounts))
        {
            entry += " as " + accounts.Single();
        }

        MostRequestsAtOnce = Math.Max(MostRequestsAtOnce, Interlocked.Increment(ref _requestsInProgress));
        await Task.Yield();
        var body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(entry);
        Bodies[entry] = body;
        Interlocked.Decrement(ref _requestsInProgress);

        if (entry == FailingRequest)
        {
            return Answer(HttpStatusCode.InternalServerError, """{"message":"response-secret"}""");
        }

        return Respond(entry, body);
    }

    private HttpResponseMessage Respond(string entry, string body)
    {
        switch (entry)
        {
            case "GET /user":
                return Answer(AcceptsTokens ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, "{}");
            case "POST /users/owner/tokens":
                return Answer(HttpStatusCode.Created, $$"""{"sha1":"{{Token}}"}""");
            case "GET /repos/owner/sample" when RepositoryExists:
                return Answer(HttpStatusCode.OK, JsonSerializer.Serialize(new { empty = RepositoryIsEmpty }));
            case "POST /user/repos":
                RepositoryExists = true;
                return Answer(HttpStatusCode.Created, "{}");
            case "POST /repos/owner/sample/contents":
                RepositoryIsEmpty = false;
                return Answer(HttpStatusCode.Created, "{}");
            case "GET /repos/owner/sample/labels":
                return Answer(HttpStatusCode.OK, JsonSerializer.Serialize(Labels.Select((name, index) => new { id = index + 1, name })));
            case "POST /repos/owner/sample/labels":
                Labels.Add(Read(body, "name"));
                return Answer(HttpStatusCode.Created, JsonSerializer.Serialize(new { id = Labels.Count }));
            case "GET /repos/owner/sample/issues":
                return Answer(HttpStatusCode.OK, JsonSerializer.Serialize(Issues.Select((title, index) => new { number = index + 1, title })));
            case var _ when entry.StartsWith("POST /repos/owner/sample/issues as ", StringComparison.Ordinal):
                Issues.Add(Read(body, "title"));
                return Answer(HttpStatusCode.Created, JsonSerializer.Serialize(new { number = Issues.Count }));
            case "GET /repos/owner/sample/hooks":
                return Answer(HttpStatusCode.OK, JsonSerializer.Serialize(Webhooks.Select(static hook => new { id = hook.Key, config = new { url = hook.Value.Address } })));
            case "POST /repos/owner/sample/hooks":
                using (var hook = JsonDocument.Parse(body))
                {
                    var config = hook.RootElement.GetProperty("config");
                    Webhooks.Add(Webhooks.Keys.Append(0).Max() + 1, (config.GetProperty("url").GetString()!, config.GetProperty("secret").GetString()!));
                }

                return Answer(HttpStatusCode.Created, "{}");
            case var _ when entry.StartsWith("DELETE /repos/owner/sample/hooks/", StringComparison.Ordinal):
                Webhooks.Remove(int.Parse(entry.AsSpan("DELETE /repos/owner/sample/hooks/".Length), CultureInfo.InvariantCulture));
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            case var _ when entry.StartsWith("GET ", StringComparison.Ordinal) || entry.StartsWith("DELETE ", StringComparison.Ordinal):
                return Answer(HttpStatusCode.NotFound, "{}");
            default:
                return Answer(HttpStatusCode.Created, "{}");
        }
    }

    private static string Read(string body, string property)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty(property).GetString()!;
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
