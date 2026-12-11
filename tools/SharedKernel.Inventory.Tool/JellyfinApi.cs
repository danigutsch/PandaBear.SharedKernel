using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends requests to the Jellyfin REST API and reads bounded JSON answers.</summary>
internal sealed class JellyfinApi
{
    private const int MaxBytes = 4_194_304;
    private readonly HttpClient http;
    private readonly string deviceId;

    /// <summary>Creates a client that never follows a redirect that could forward a token or password.</summary>
    /// <param name="http">The client, with no redirect handling of its own.</param>
    /// <param name="origin">The server origin.</param>
    /// <param name="deviceId">The device identity of the tool's sessions.</param>
    internal JellyfinApi(HttpClient http, Uri origin, string deviceId)
    {
        this.http = http;
        this.deviceId = deviceId;
        http.BaseAddress = new Uri(origin.GetLeftPart(UriPartial.Authority) + "/");
    }

    /// <summary>Builds the authorization header, which carries the token too: Jellyfin 12 rejects a token that is sent only as <c>X-Emby-Token</c>.</summary>
    /// <remarks>The sign-in is rejected with a 400 that names nothing when the client, device, device id or version is missing.</remarks>
    /// <param name="device">The device identity.</param>
    /// <param name="token">The access token, or <see langword="null"/> before sign-in.</param>
    internal static string Header(string device, string? token)
    {
        var header = $"MediaBrowser Client=\"SharedKernel Inventory\", Device=\"{device}\", DeviceId=\"{device}\", Version=\"1.0.0\"";
        return token is null ? header : $"{header}, Token=\"{token}\"";
    }

    /// <summary>Reports whether the startup wizard is unfinished. The startup routes answer only until the wizard completes, which is the signal itself.</summary>
    /// <exception cref="HttpRequestException">The server answered with anything but success or a plain refusal of the startup route.</exception>
    internal async Task<bool> WizardPending(CancellationToken ct)
    {
        using var response = await Dispatch(HttpMethod.Get, "Startup/User", null, null, ct).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return true;
        }

        return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound ? false : throw Failure(response.StatusCode);
    }

    /// <summary>Signs in by name and returns the session, or <see langword="null"/> when the server refuses the credential.</summary>
    /// <exception cref="HttpRequestException">The server answered with anything but success or a refusal of the credential.</exception>
    /// <exception cref="InvalidDataException">The server accepted the sign-in but returned no token.</exception>
    internal async Task<JellyfinSession?> SignIn(string name, string password, CancellationToken ct)
    {
        using var response = await Dispatch(HttpMethod.Post, "Users/AuthenticateByName", null, new JsonObject { ["Username"] = name, ["Pw"] = password }, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        var answer = response.IsSuccessStatusCode ? await Read(response, ct).ConfigureAwait(false) : throw Failure(response.StatusCode);
        return answer is JsonObject body && body["AccessToken"] is JsonValue token && token.TryGetValue<string>(out var text) && text.Length > 0
            && body["User"]?["Id"] is JsonValue id && id.TryGetValue<string>(out var userId) && userId.Length > 0
                ? new JellyfinSession(text, userId, body["User"]?["Name"] is JsonValue reported && reported.TryGetValue<string>(out var reportedName) ? reportedName : null,
                    body["User"]?["Policy"]?["IsAdministrator"] is JsonValue flag && flag.TryGetValue<bool>(out var administrator) ? administrator : null) : throw new InvalidDataException("The server accepted the sign-in but returned no access token.");
    }

    /// <summary>Sends one request and returns the JSON answer, or <see langword="null"/> for an empty body.</summary>
    /// <exception cref="HttpRequestException">The server did not answer or refused the request.</exception>
    /// <exception cref="InvalidDataException">The answer is larger than the limit or is not JSON.</exception>
    internal async Task<JsonNode?> Send(HttpMethod method, string path, JellyfinSession? session, JsonObject? body, CancellationToken ct)
    {
        using var response = await Dispatch(method, path, session?.Token, body, ct).ConfigureAwait(false);
        return response.IsSuccessStatusCode ? await Read(response, ct).ConfigureAwait(false) : throw Failure(response.StatusCode);
    }

    /// <summary>Reads a document that must be a JSON object.</summary>
    /// <exception cref="InvalidDataException">The answer is not a JSON object.</exception>
    internal async Task<JsonObject> Document(string path, JellyfinSession session, CancellationToken ct)
        => await Send(HttpMethod.Get, path, session, null, ct).ConfigureAwait(false) as JsonObject ?? throw Malformed();

    /// <summary>Reads a list that must be a JSON array of objects.</summary>
    /// <exception cref="InvalidDataException">The answer is not an array of objects.</exception>
    internal async Task<IReadOnlyList<JsonObject>> List(string path, JellyfinSession session, CancellationToken ct)
        => await Send(HttpMethod.Get, path, session, null, ct).ConfigureAwait(false) is JsonArray array && array.All(static item => item is JsonObject)
            ? [.. array.Select(static item => (JsonObject)item!)] : throw Malformed();

    private async Task<HttpResponseMessage> Dispatch(HttpMethod method, string path, string? token, JsonObject? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", Header(deviceId, token));
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
    }

    private static async Task<JsonNode?> Read(HttpResponseMessage response, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadContent(response.Content, MaxBytes, ct).ConfigureAwait(false) ?? throw Malformed();
        return bytes.Length == 0 ? null : JsonNode.Parse(bytes);
    }

    private static HttpRequestException Failure(HttpStatusCode status) => new($"The server answered {(int)status}.", null, status);

    private static InvalidDataException Malformed() => new("The Jellyfin response was incomplete, oversized or not in the documented shape.");
}
