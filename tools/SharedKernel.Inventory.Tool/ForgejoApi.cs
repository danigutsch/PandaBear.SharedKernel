using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.Forgejo;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends token-authenticated requests to the Forgejo REST API and reads bounded JSON responses.</summary>
internal sealed class ForgejoApi
{
    private const int MaxBytes = 1_048_576;
    private const int MaxPages = 200;
    private readonly HttpClient http;

    /// <summary>Creates a client whose every request carries the token, and which never follows a redirect that could forward it.</summary>
    internal ForgejoApi(HttpClient http, Uri server, string token)
    {
        this.http = http;
        http.BaseAddress = new Uri(server.GetLeftPart(UriPartial.Authority) + "/api/v1/");
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", token);
    }

    /// <summary>Sends one request and returns the JSON document of the response, or <see langword="null"/> for an empty body.</summary>
    /// <exception cref="HttpRequestException">Forgejo did not answer or refused the request.</exception>
    /// <exception cref="InvalidDataException">The response is larger than 1 MiB or is not JSON.</exception>
    internal async Task<JsonNode?> Send(HttpMethod method, string path, JsonObject? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path.TrimStart('/'));
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await Read(response, ct).ConfigureAwait(false);
    }

    /// <summary>Reads a path whose answer is a JSON array of objects, without paging.</summary>
    /// <exception cref="InvalidDataException">The response is not an array of objects.</exception>
    internal async Task<IReadOnlyList<JsonObject>> Array(string path, CancellationToken ct)
        => Objects(await Send(HttpMethod.Get, path, null, ct).ConfigureAwait(false));

    /// <summary>Reads every page of a list whose path has no query, or fails rather than return a partial list.</summary>
    /// <exception cref="InvalidDataException">A page is not an array of objects, or the list has more pages than the tool reads.</exception>
    internal async Task<IReadOnlyList<JsonObject>> List(string path, CancellationToken ct)
    {
        return await ForgejoPager.ReadAll(async (number, token) =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{path.TrimStart('/')}?limit={ForgejoPager.PageSize}&page={number}");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return ForgejoPager.Page(Objects(await Read(response, token).ConfigureAwait(false)), response.Headers);
        }, MaxPages, "A Forgejo list", ct).ConfigureAwait(false);
    }

    /// <summary>Returns a required, nonblank string member.</summary>
    /// <exception cref="InvalidDataException">The member is missing or is not a nonblank string.</exception>
    internal static string Text(JsonObject node, string name)
        => node[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : throw Malformed();

    /// <summary>Returns a string member that may be absent or null, as an empty string.</summary>
    internal static string OptionalText(JsonObject node, string name)
        => node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;

    private static IReadOnlyList<JsonObject> Objects(JsonNode? node)
        => node is JsonArray array && array.All(static item => item is JsonObject) ? [.. array.Select(static item => (JsonObject)item!)] : throw Malformed();

    private static async Task<JsonNode?> Read(HttpResponseMessage response, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadContent(response.Content, MaxBytes, ct).ConfigureAwait(false) ?? throw Malformed();
        return bytes.Length == 0 ? null : JsonNode.Parse(bytes);
    }

    private static InvalidDataException Malformed() => new("The Forgejo response was incomplete, oversized or not in the documented shape.");
}
