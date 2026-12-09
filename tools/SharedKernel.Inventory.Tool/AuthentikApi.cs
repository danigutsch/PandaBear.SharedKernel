using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends bearer-authenticated requests to the Authentik REST API and reads bounded JSON responses.</summary>
internal sealed class AuthentikApi
{
    private const int MaxBytes = 8_388_608;
    private const int MaxPages = 500;
    private readonly HttpClient http;

    /// <summary>Creates a client whose every request carries the token, and which never follows a redirect that could forward it.</summary>
    internal AuthentikApi(HttpClient http, Uri server, string token)
    {
        this.http = http;
        http.BaseAddress = new Uri(server.GetLeftPart(UriPartial.Authority) + "/api/v3/");
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    /// <summary>Reads one path whose answer is a JSON object.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer, redirected, or refused the request.</exception>
    /// <exception cref="InvalidDataException">The response is oversized or is not a JSON object.</exception>
    internal async Task<JsonObject> Get(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await BoundedReader.ReadContent(response.Content, MaxBytes, ct).ConfigureAwait(false);
        return bytes is not null && JsonNode.Parse(bytes) is JsonObject body ? body : throw Malformed();
    }

    /// <summary>Asks Authentik to perform the action at a path that takes no body, and requires a success status.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer, redirected, or refused the request.</exception>
    internal async Task Post(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Sends one request with an optional JSON body and returns the JSON document of the response, or <see langword="null"/> for an empty body.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer, redirected, or refused the request.</exception>
    /// <exception cref="InvalidDataException">The response is oversized or is not JSON.</exception>
    internal async Task<JsonNode?> Send(HttpMethod method, string path, JsonObject? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await BoundedReader.ReadContent(response.Content, MaxBytes, ct).ConfigureAwait(false) ?? throw Malformed();
        return bytes.Length == 0 ? null : JsonNode.Parse(bytes);
    }

    /// <summary>Reads a path whose answer is a JSON array of objects, without paging.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer, redirected, or refused the request.</exception>
    /// <exception cref="InvalidDataException">The response is oversized or is not an array of objects.</exception>
    internal async Task<IReadOnlyList<JsonObject>> Array(string path, CancellationToken ct)
        => await Send(HttpMethod.Get, path, null, ct).ConfigureAwait(false) is JsonArray items && items.All(static item => item is JsonObject)
            ? [.. items.Select(static item => (JsonObject)item!)]
            : throw Malformed();

    /// <summary>Reads every page of a list, or fails rather than return a partial list.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer, redirected, or refused a request.</exception>
    /// <exception cref="InvalidDataException">A page is not in the documented shape, or the list has more pages than the tool reads.</exception>
    internal async Task<IReadOnlyList<JsonObject>> List(string path, CancellationToken ct)
    {
        var separator = path.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        var objects = new List<JsonObject>();
        var page = 1;
        while (page <= MaxPages)
        {
            var body = await Get($"{path}{separator}page={page}&page_size=200", ct).ConfigureAwait(false);
            if (body["results"] is not JsonArray results || results.Any(static item => item is not JsonObject))
            {
                throw Malformed();
            }

            objects.AddRange(results.Select(static item => (JsonObject)item!));
            var next = Next(body);
            if (next <= page)
            {
                return objects;
            }

            page = next;
        }

        throw new InvalidDataException("An Authentik list has more pages than the tool reads.");
    }

    /// <summary>Returns a string member, or <see langword="null"/> when it is absent, null, blank or not a string.</summary>
    internal static string? Text(JsonObject node, string name)
        => node[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    private static int Next(JsonObject body)
    {
        if (body["pagination"] is null)
        {
            return 0;
        }

        if (body["pagination"] is not JsonObject pagination)
        {
            throw Malformed();
        }

        return pagination["next"] is null ? 0 : pagination["next"] is JsonValue next && next.TryGetValue<int>(out var number) ? number : throw Malformed();
    }

    private static InvalidDataException Malformed() => new("The Authentik response was incomplete, oversized or not in the documented shape.");
}
