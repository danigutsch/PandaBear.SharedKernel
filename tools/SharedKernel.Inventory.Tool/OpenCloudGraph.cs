using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the graph API and WebDAV files of one instance with a single credential, read-only and with bounded bodies.</summary>
/// <param name="http">The non-redirecting client.</param>
/// <param name="server">The instance origin.</param>
/// <param name="credential">The Basic credential of the account being checked.</param>
/// <param name="timeout">The deadline of each request, including its body.</param>
internal sealed class OpenCloudGraph(HttpClient http, Uri server, AuthenticationHeaderValue credential, TimeSpan timeout)
{
    private const int MaxBody = 4_194_304;

    /// <summary>The largest sentinel file that is read and hashed.</summary>
    internal const int MaxFile = 16_777_216;

    /// <summary>Reads one graph path and decodes a JSON object answer.</summary>
    internal async Task<OpenCloudGraphAnswer> Get(string path, CancellationToken ct)
    {
        var (status, bytes) = await Fetch(path, MaxBody, ct).ConfigureAwait(false);
        return new(status, status == HttpStatusCode.OK ? Decode(bytes) : null);
    }

    /// <summary>Reads one file of the account's space, or <see langword="null"/> bytes when it is absent, refused or larger than the limit.</summary>
    internal async Task<(HttpStatusCode Status, byte[]? Bytes)> File(string path, CancellationToken ct)
        => await Fetch(OpenCloudNames.WebDavPath + string.Join('/', path.Split('/').Select(Uri.EscapeDataString)), MaxFile, ct).ConfigureAwait(false);

    private static JsonObject? Decode(byte[]? bytes)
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

    private async Task<(HttpStatusCode Status, byte[]? Bytes)> Fetch(string relative, int limit, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(server, relative));
        request.Headers.Authorization = credential;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        var bytes = response.StatusCode == HttpStatusCode.OK ? await BoundedReader.ReadContent(response.Content, limit, deadline.Token).ConfigureAwait(false) : null;
        return (response.StatusCode, bytes);
    }
}
