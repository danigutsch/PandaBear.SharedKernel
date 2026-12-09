using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Communicates with the native onboarding, login-flow and authenticated configuration HTTP routes.</summary>
internal sealed class HomeAssistantApi(HttpClient http, HomeAssistantSite site) : IAsyncDisposable
{
    private readonly HashSet<string> refreshTokens = new(StringComparer.Ordinal);

    private string ClientId => site.Origin.GetLeftPart(UriPartial.Authority);

    /// <summary>The four required upstream steps in their native completion order.</summary>
    internal static readonly string[] Steps = ["user", "core_config", "analytics", "integration"];

    /// <summary>Reads each onboarding flag or the missing route on a fully configured, restarted appliance.</summary>
    /// <exception cref="InvalidDataException">The onboarding response omits, repeats or misstates a required step.</exception>
    internal async Task<HashSet<string>?> Pending(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(site.Origin, "/api/onboarding"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        // Core removes the onboarding views on startup after all four steps have been saved.
        if (response.StatusCode == HttpStatusCode.NotFound)
        { return null; }
        response.EnsureSuccessStatusCode();
        var entries = await Read(response.Content, ct).ConfigureAwait(false) as JsonArray ?? throw Invalid();
        var known = new HashSet<string>(StringComparer.Ordinal);
        var pending = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in entries)
        {
            var step = Required(row, "step");
            if (!Steps.Contains(step) || !known.Add(step) || row?["done"] is not JsonValue status || !status.TryGetValue<bool>(out var done))
            { throw Invalid(); }
            if (!done)
            { pending.Add(step); }
        }

        return known.Count == Steps.Length ? pending : throw Invalid();
    }

    /// <summary>Authenticates the declared permanent owner through the native login flow.</summary>
    /// <exception cref="InvalidDataException">The login flow was refused or returned an unusable flow or grant.</exception>
    internal async Task<string> Login(string password, CancellationToken ct) => await Login(site.Username, password, ct).ConfigureAwait(false);

    /// <summary>Authenticates the named account through the native login flow; the grant is revoked when this instance is disposed.</summary>
    /// <exception cref="InvalidDataException">The login flow was refused or returned an unusable flow or grant.</exception>
    internal async Task<string> Login(string username, string password, CancellationToken ct)
    {
        var start = await Post("/auth/login_flow", new() { ["client_id"] = ClientId, ["handler"] = new JsonArray("homeassistant", null), ["redirect_uri"] = site.Origin.AbsoluteUri }, null, ct).ConfigureAwait(false);
        var flow = Required(start, "flow_id");
        if (flow.Length > 128 || !flow.All(char.IsAsciiLetterOrDigit))
        { throw Invalid(); }
        var result = await Post("/auth/login_flow/" + flow, new() { ["username"] = username, ["password"] = password, ["client_id"] = ClientId }, null, ct).ConfigureAwait(false);
        if ((string?)result["type"] != "create_entry")
        { throw Invalid(); }
        return await Exchange(Required(result, "result"), ct).ConfigureAwait(false);
    }

    /// <summary>Creates the first account and exchanges its one-time authorization code.</summary>
    internal async Task<string> CreateOwner(string password, CancellationToken ct)
    {
        var created = await Post("/api/onboarding/users", new()
        {
            ["client_id"] = ClientId,
            ["name"] = site.Name,
            ["username"] = site.Username,
            ["password"] = password,
            ["language"] = site.Language
        }, null, ct).ConfigureAwait(false);
        return await Exchange(Required(created, "auth_code"), ct).ConfigureAwait(false);
    }

    /// <summary>Completes an authenticated onboarding step.</summary>
    internal async Task Complete(string step, string token, CancellationToken ct)
    {
        JsonObject payload = step == "integration" ? new() { ["client_id"] = ClientId, ["redirect_uri"] = site.Origin.AbsoluteUri } : [];
        await Post("/api/onboarding/" + step, payload, token, ct).ConfigureAwait(false);
    }

    /// <summary>Reads the authoritative location through the independent authenticated REST API.</summary>
    internal async Task<JsonObject> Configuration(string token, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(site.Origin, "/api/config"));
        return await Send(req, token, ct).ConfigureAwait(false);
    }

    /// <summary>Revokes each refresh grant that this invocation obtained, including after interrupted work.</summary>
    /// <exception cref="InvalidDataException">The appliance did not confirm revocation of an obtained grant.</exception>
    public async ValueTask DisposeAsync()
    {
        var refused = false;
        foreach (var token in refreshTokens)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(site.Origin, "/auth/token"))
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["action"] = "revoke", ["token"] = token })
            };
            try
            {
                using var response = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                refused |= !response.IsSuccessStatusCode;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                refused = true;
            }
        }

        if (refused)
        { throw new InvalidDataException("A controller login grant could not be revoked."); }
    }

    private async Task<string> Exchange(string code, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(site.Origin, "/auth/token"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code, ["client_id"] = ClientId })
        };
        var session = await Send(req, null, ct).ConfigureAwait(false);
        refreshTokens.Add(Required(session, "refresh_token"));
        return Required(session, "access_token");
    }

    private async Task<JsonObject> Post(string path, JsonObject data, string? token, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(site.Origin, path)) { Content = new StringContent(data.ToJsonString(), Encoding.UTF8, "application/json") };
        return await Send(req, token, ct).ConfigureAwait(false);
    }

    private async Task<JsonObject> Send(HttpRequestMessage req, string? token, CancellationToken ct)
    {
        if (token is not null)
        { req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token); }
        using var response = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await Read(response.Content, ct).ConfigureAwait(false) as JsonObject ?? throw Invalid();
    }

    private static async Task<JsonNode?> Read(HttpContent content, CancellationToken ct)
        => JsonNode.Parse(await BoundedReader.ReadContent(content, 1_048_576, ct).ConfigureAwait(false) ?? throw Invalid());

    private static string Required(JsonNode? obj, string name)
        => obj?[name] is JsonValue field && field.TryGetValue<string>(out var value) && !string.IsNullOrWhiteSpace(value) ? value : throw Invalid();

    private static InvalidDataException Invalid() => new("The native Home Assistant response was incomplete or refused.");
}
