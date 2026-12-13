using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Measures what a bearer token may read on a Technitium server, by presenting only that token.</summary>
/// <param name="http">The client of the DNS server.</param>
/// <param name="deadline">The deadline of each request, or <see langword="null"/> for twenty seconds.</param>
internal sealed class MetricsTokenProbe(HttpClient http, TimeSpan? deadline = null)
{
    private const int MaxBytes = 4_194_304;
    private readonly TimeSpan limit = deadline ?? TimeSpan.FromSeconds(20);

    /// <summary>The endpoint the metrics scrape must be able to read.</summary>
    internal const string MetricsPath = "api/dashboard/metrics/text";

    /// <summary>Endpoints a view-only token must be refused: Settings and Administration.</summary>
    internal static readonly string[] PrivilegedPaths = ["api/settings/get", "api/admin/users/list"];

    /// <summary>Reads the metrics endpoint and requires a nonempty text body, not an error envelope.</summary>
    internal async Task<bool> ReadsMetrics(string token, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Get, MetricsPath, token);
        var body = await OperatorHttp.TrySend(http, request, limit, static response => response.StatusCode == HttpStatusCode.OK ? MaxBytes : null, static (_, bytes) => bytes ?? [], ct).ConfigureAwait(false);
        return body is { Length: > 0 } && !body.AsSpan().TrimStart((byte)' ').StartsWith("{"u8);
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
            if (await Reaches(path, token, ct).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<bool> Reaches(string path, string token, CancellationToken ct)
    {
        using var content = new FormUrlEncodedContent([]);
        using var request = Request(HttpMethod.Post, path, token);
        request.Content = content;
        var (refused, body) = await OperatorHttp.Send(http, request, limit, static response => response.IsSuccessStatusCode ? MaxBytes : null,
            static (response, bytes) => (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, bytes), ct).ConfigureAwait(false);
        if (refused)
        {
            return false;
        }

        var answer = body is null ? null : JsonNode.Parse(body) as JsonObject;
        return (string?)answer?["status"] switch
        {
            "ok" => true,
            "error" when ((string?)answer!["errorMessage"])?.Contains("denied", StringComparison.OrdinalIgnoreCase) == true => false,
            _ => throw new InvalidDataException("An unrecognised answer was returned for a privileged probe.")
        };
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
