using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The one way the tool speaks HTTP to a service it operates: a direct transport that follows no redirect, keeps no cookie, uses no
/// proxy and checks certificate revocation, and requests whose answers are read only up to a bound.
/// </summary>
internal static class OperatorHttp
{
    /// <summary>Creates the transport of one operator session.</summary>
    internal static HttpClientHandler Handler() => new() { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, CheckCertificateRevocationList = true };

    /// <summary>Creates a client that owns its transport and has no deadline of its own, because every request carries one.</summary>
    /// <param name="openTransport">Opens the transport, or <see langword="null"/> for <see cref="Handler"/>.</param>
    /// <param name="origin">The absolute address that relative requests go to, or <see langword="null"/> when every request is absolute.</param>
    internal static HttpClient Client(Func<HttpMessageHandler>? openTransport, string? origin = null)
        => new((openTransport ?? Handler)()) { BaseAddress = origin is null ? null : new Uri(origin), Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Returns whether a request got no answer: the connection failed, or its own deadline passed while the caller's cancellation did not.</summary>
    /// <param name="error">The failure.</param>
    /// <param name="ct">The caller's cancellation, which is never treated as a missing answer.</param>
    internal static bool NoAnswer(Exception error, CancellationToken ct)
        => error is HttpRequestException or IOException || (error is OperationCanceledException && !ct.IsCancellationRequested);

    /// <summary>Sends one request with its own deadline, reads at most the bound of its body that <paramref name="bodyLimit"/> names, and maps the answer.</summary>
    /// <typeparam name="T">The mapped answer.</typeparam>
    /// <param name="http">The client.</param>
    /// <param name="request">The request, which stays owned by the caller.</param>
    /// <param name="deadline">How long the request and its body may take.</param>
    /// <param name="bodyLimit">The most bytes of the body to read for a response, or <see langword="null"/> to read none.</param>
    /// <param name="answer">Maps the response and its body, <see langword="null"/> when it was not read or was larger than the bound.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="HttpRequestException">There was no answer.</exception>
    /// <exception cref="IOException">The body could not be read.</exception>
    /// <exception cref="OperationCanceledException">The deadline passed or the caller cancelled.</exception>
    internal static async Task<T> Send<T>(HttpClient http, HttpRequestMessage request, TimeSpan deadline, Func<HttpResponseMessage, int?> bodyLimit,
        Func<HttpResponseMessage, byte[]?, T> answer, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
        var body = bodyLimit(response) is { } max ? await BoundedReader.ReadContent(response.Content, max, limit.Token).ConfigureAwait(false) : null;
        return answer(response, body);
    }

    /// <summary>Sends one request like <see cref="Send{T}"/>, and returns <see langword="null"/> when it got no answer.</summary>
    /// <typeparam name="T">The mapped answer.</typeparam>
    /// <exception cref="OperationCanceledException">The caller cancelled.</exception>
    internal static async Task<T?> TrySend<T>(HttpClient http, HttpRequestMessage request, TimeSpan deadline, Func<HttpResponseMessage, int?> bodyLimit,
        Func<HttpResponseMessage, byte[]?, T> answer, CancellationToken ct)
        where T : class
    {
        try
        {
            return await Send(http, request, deadline, bodyLimit, answer, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (NoAnswer(ex, ct))
        {
            return null;
        }
    }

    /// <summary>Creates a UTF-8 JSON request body.</summary>
    internal static StringContent Json(JsonNode body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    /// <summary>Reads a JSON answer of at most <paramref name="maxBytes"/>, or <see langword="null"/> for an empty body.</summary>
    /// <param name="response">The response.</param>
    /// <param name="maxBytes">The largest body accepted.</param>
    /// <param name="malformed">Creates the failure for a larger body.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="InvalidDataException">The body is larger than the bound, when <paramref name="malformed"/> creates that failure.</exception>
    /// <exception cref="System.Text.Json.JsonException">The body is not JSON.</exception>
    internal static async Task<JsonNode?> ReadJson(HttpResponseMessage response, int maxBytes, Func<Exception> malformed, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadContent(response.Content, maxBytes, ct).ConfigureAwait(false) ?? throw malformed();
        return bytes.Length == 0 ? null : JsonNode.Parse(bytes);
    }
}
