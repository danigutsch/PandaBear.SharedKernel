using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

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
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(origin, path));
            if (credential is var (user, password))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
            }

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            return status == 200 ? new(status, await Read(response, limit.Token).ConfigureAwait(false)) : new(status, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return new(0, null);
        }
    }

    private static async Task<JsonObject?> Read(HttpResponseMessage response, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadContent(response.Content, MaxBytes, ct).ConfigureAwait(false);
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
