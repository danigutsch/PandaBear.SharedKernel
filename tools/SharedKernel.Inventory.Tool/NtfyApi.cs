using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends only GET requests to ntfy servers, with one optional Basic credential per request, and reads bounded answers.</summary>
internal sealed class NtfyApi(HttpClient http, TimeSpan deadline)
{
    private const int MaxBytes = 65_536;

    /// <summary>Reads one path as the named user, or anonymously when <paramref name="credential"/> is <see langword="null"/>. An HTTP status is an answer, not a failure.</summary>
    /// <param name="origin">The server origin.</param>
    /// <param name="path">The absolute path to read.</param>
    /// <param name="credential">The user name and password, or <see langword="null"/> to send no credential.</param>
    /// <param name="ct">Cancels the read.</param>
    internal async Task<NtfyAnswer> Get(Uri origin, string path, (string User, string Password)? credential, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(origin, path));
        if (credential is var (user, password))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
        }

        return await OperatorHttp.TrySend(http, request, deadline, static response => response.StatusCode == HttpStatusCode.OK ? MaxBytes : null,
            static (response, bytes) => response.StatusCode == HttpStatusCode.OK ? new NtfyAnswer(200, Read(bytes)) : new NtfyAnswer((int)response.StatusCode, null), ct).ConfigureAwait(false) ?? new(0, null);
    }

    private static JsonObject? Read(byte[]? bytes)
    {
        try
        {
            return bytes is null ? null : JsonNode.Parse(bytes) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
