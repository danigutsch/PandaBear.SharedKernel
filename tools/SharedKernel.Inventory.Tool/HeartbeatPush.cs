using System.Globalization;
using System.Net.Http.Headers;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends one report to a Gatus external endpoint: an empty POST with the token only in the <c>Authorization</c> header.</summary>
internal static class HeartbeatPush
{
    /// <summary>Sends the report once.</summary>
    /// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the direct one bound to the declared address.</param>
    /// <param name="site">The declaration.</param>
    /// <param name="report">What is reported.</param>
    /// <param name="token">The token, already checked.</param>
    /// <param name="deadline">How long the request may take.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>Whether the server answered with a 2xx status; anything else, including a redirect, a timeout and a transport failure, is <see langword="false"/>.</returns>
    internal static async Task<bool> Send(Func<HttpMessageHandler>? openTransport, HeartbeatDeclaration site, HeartbeatReport report, string token, TimeSpan deadline, CancellationToken ct)
    {
        try
        {
            var key = string.Create(CultureInfo.InvariantCulture, $"{site.Group}_{report.Service}-{(report.Result is null ? "controller" : "result")}");
            var success = report.Result == "failure" ? "false" : "true";
            using var handler = (openTransport ?? (() => HeartbeatTransport.Open(site.Address)))();
            using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(site.Origin, $"api/v1/endpoints/{key}/external?success={success}")) { Content = new ByteArrayContent([]) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(deadline);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            return (int)response.StatusCode is >= 200 and < 300;
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
        {
            return false;
        }
    }
}
