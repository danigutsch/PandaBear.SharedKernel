using System.Net.Http.Headers;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Sends single GET requests, and the few POST requests that a check declares, with a deadline per request. It follows no redirect, keeps no
/// cookie and treats any HTTP status as an answer; a missing answer is the status zero, which no check treats as healthy.
/// </summary>
internal sealed class SmokeClient(HttpClient http, TimeSpan deadline, string agent, int maxBytes = 262_144)
{

    /// <summary>Reads one URL.</summary>
    /// <param name="url">The absolute URL.</param>
    /// <param name="headers">Extra request headers, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the request.</param>
    internal async Task<SmokeAnswer> Get(Uri url, IReadOnlyDictionary<string, string>? headers, CancellationToken ct)
        => await Send(HttpMethod.Get, url, null, headers, ct).ConfigureAwait(false);

    /// <summary>Posts one body to one URL.</summary>
    /// <param name="url">The absolute URL.</param>
    /// <param name="content">The body.</param>
    /// <param name="headers">Extra request headers, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the request.</param>
    internal async Task<SmokeAnswer> Post(Uri url, HttpContent content, IReadOnlyDictionary<string, string>? headers, CancellationToken ct)
        => await Send(HttpMethod.Post, url, content, headers, ct).ConfigureAwait(false);

    /// <summary>Sends one depth-zero WebDAV <c>PROPFIND</c> that asks for no property.</summary>
    /// <param name="url">The absolute URL.</param>
    /// <param name="headers">Extra request headers, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the request.</param>
    internal async Task<SmokeAnswer> PropFind(Uri url, IReadOnlyDictionary<string, string>? headers, CancellationToken ct)
    {
        var all = new Dictionary<string, string>(headers ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase) { ["Depth"] = "0" };
        using var body = new StringContent("""<?xml version="1.0"?><propfind xmlns="DAV:"><prop/></propfind>""", Encoding.UTF8, "application/xml");
        return await Send(new HttpMethod("PROPFIND"), url, body, all, ct).ConfigureAwait(false);
    }

    /// <summary>Builds a <c>Basic</c> authorization header value that is sent to one URL and never printed.</summary>
    internal static string Basic(string user, string password) => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"));

    private async Task<SmokeAnswer> Send(HttpMethod method, Uri url, HttpContent? content, IReadOnlyDictionary<string, string>? headers, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline);
        try
        {
            using var request = new HttpRequestMessage(method, url) { Content = content };
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue(agent, "1"));
            foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            var bytes = await BoundedReader.ReadContent(response.Content, maxBytes, limit.Token).ConfigureAwait(false);
            var cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values.Select(static value => Pair(value)).ToArray() : [];
            var location = response.Headers.Location is { IsAbsoluteUri: false } relative ? new Uri(url, relative) : response.Headers.Location;
            return new((int)response.StatusCode, location, bytes is null ? string.Empty : Encoding.UTF8.GetString(bytes), cookies, Received(response), bytes);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return SmokeAnswer.Silent;
        }
    }

    private static Dictionary<string, string> Received(HttpResponseMessage response)
    {
        var received = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in response.Headers.Concat(response.Content.Headers).Where(static header => !header.Key.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase)))
        {
            received[header.Key] = string.Join(',', header.Value);
        }

        return received;
    }

    private static string Pair(string setCookie)
        => setCookie.Contains("Max-Age=0", StringComparison.OrdinalIgnoreCase) ? setCookie.Split(';')[0].Split('=')[0] + "=" : setCookie.Split(';')[0];
}
