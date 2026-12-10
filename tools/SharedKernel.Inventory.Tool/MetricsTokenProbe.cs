using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Measures what a bearer token may read on a Technitium server, by presenting only that token.</summary>
/// <param name="http">The client of the DNS server.</param>
/// <param name="deadline">The deadline of each request, or <see langword="null"/> for twenty seconds.</param>
internal sealed class MetricsTokenProbe(HttpClient http, TimeSpan? deadline = null)
{
    /// <summary>The endpoint the metrics scrape must be able to read.</summary>
    internal const string MetricsPath = "api/dashboard/metrics/text";

    /// <summary>Endpoints a view-only token must be refused: Settings and Administration.</summary>
    internal static readonly string[] PrivilegedPaths = ["api/settings/get", "api/admin/users/list"];

    /// <summary>Reads the metrics endpoint and requires a nonempty text body, not an error envelope.</summary>
    internal async Task<bool> ReadsMetrics(string token, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline ?? TimeSpan.FromSeconds(20));
        using var request = Request(HttpMethod.Get, MetricsPath, token);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            var body = response.StatusCode == HttpStatusCode.OK ? await BoundedReader.ReadContent(response.Content, 4_194_304, limit.Token).ConfigureAwait(false) : null;
            return body is { Length: > 0 } && !body.AsSpan().TrimStart((byte)' ').StartsWith("{"u8);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Reports whether the token can read anything beyond the dashboard.</summary>
    /// <remarks>
    /// Fails closed: only an explicit access-denied answer counts as a refusal. A timeout, a server error or a reply this code does not
    /// recognise throws, because "could not ask" read as "refused" would keep a token whose power was never measured.
    /// </remarks>
    /// <exception cref="InvalidDataException">An answer was neither a grant nor an explicit refusal.</exception>
    internal async Task<bool> ReachesPrivileged(string token, CancellationToken ct)
    {
        foreach (var path in PrivilegedPaths)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(deadline ?? TimeSpan.FromSeconds(20));
            using var request = Request(HttpMethod.Post, path, token);
            request.Content = new FormUrlEncodedContent([]);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                continue;
            }

            var body = response.IsSuccessStatusCode ? await BoundedReader.ReadContent(response.Content, 4_194_304, limit.Token).ConfigureAwait(false) : null;
            if (body is null || JsonNode.Parse(body) is not JsonObject answer)
            {
                throw new InvalidDataException("An unrecognised answer was returned for a privileged probe.");
            }

            var status = (string?)answer["status"];
            if (status == "ok")
            {
                return true;
            }

            if (status != "error" || ((string?)answer["errorMessage"])?.Contains("denied", StringComparison.OrdinalIgnoreCase) != true)
            {
                throw new InvalidDataException("An unrecognised answer was returned for a privileged probe.");
            }
        }

        return false;
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
