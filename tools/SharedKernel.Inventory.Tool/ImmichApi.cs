using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends requests to the Immich REST API and reads bounded JSON responses; a credential only ever travels in a header.</summary>
internal sealed class ImmichApi
{
    private const int MaxBytes = 16_777_216;
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(60);
    private readonly HttpClient http;

    /// <summary>Creates a client for the instance whose origin is <paramref name="server"/>; the transport must not follow a redirect that could forward a credential.</summary>
    internal ImmichApi(HttpClient http, Uri server)
    {
        this.http = http;
        http.BaseAddress = new Uri(server.GetLeftPart(UriPartial.Authority) + "/api/");
        http.Timeout = Timeout.InfiniteTimeSpan;
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>Gets or sets the access token of a login session, sent as a bearer credential.</summary>
    internal string? Bearer { get; set; }

    /// <summary>Gets or sets an API key, sent in its own header.</summary>
    internal string? ApiKey { get; set; }

    /// <summary>Sends one JSON request and returns the status with the JSON of the response, without treating a refusal as a failure.</summary>
    /// <exception cref="InvalidDataException">The response is larger than the bound or is not JSON.</exception>
    internal async Task<(HttpStatusCode Status, JsonNode? Body)> Try(HttpMethod method, string path, JsonObject? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path.TrimStart('/'));
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return await Dispatch(request, CallTimeout, ct).ConfigureAwait(false);
    }

    /// <summary>Sends one JSON request and returns the JSON of the response, or <see langword="null"/> for an empty body.</summary>
    /// <exception cref="HttpRequestException">Immich did not answer or refused the request.</exception>
    /// <exception cref="InvalidDataException">The response is larger than the bound or is not JSON.</exception>
    internal async Task<JsonNode?> Send(HttpMethod method, string path, JsonObject? body, CancellationToken ct)
    {
        var (status, node) = await Try(method, path, body, ct).ConfigureAwait(false);
        return (int)status is >= 200 and < 300 ? node : throw new HttpRequestException("Immich refused the request.", null, status);
    }

    /// <summary>Sends a prepared body, such as one file, with its own deadline, and the checksum the server verifies the received bytes against.</summary>
    /// <exception cref="HttpRequestException">Immich did not answer or refused the request.</exception>
    /// <exception cref="InvalidDataException">The response is larger than the bound or is not JSON.</exception>
    internal async Task<JsonNode?> Post(string path, HttpContent content, string checksum, TimeSpan timeout, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path.TrimStart('/')) { Content = content };
        request.Headers.Add("x-immich-checksum", checksum);

        var (status, node) = await Dispatch(request, timeout, ct).ConfigureAwait(false);
        return (int)status is >= 200 and < 300 ? node : throw new HttpRequestException("Immich refused the upload.", null, status);
    }

    private async Task<(HttpStatusCode, JsonNode?)> Dispatch(HttpRequestMessage request, TimeSpan timeout, CancellationToken ct)
    {
        if (Bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Bearer);
        }

        if (ApiKey is not null)
        {
            request.Headers.Add("x-api-key", ApiKey);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        var bytes = await BoundedReader.ReadContent(response.Content, MaxBytes, deadline.Token).ConfigureAwait(false) ?? throw new InvalidDataException("The Immich response is larger than the bound.");
        return (response.StatusCode, (int)response.StatusCode is >= 200 and < 300 && bytes.Length > 0 ? JsonNode.Parse(bytes) : null);
    }
}
