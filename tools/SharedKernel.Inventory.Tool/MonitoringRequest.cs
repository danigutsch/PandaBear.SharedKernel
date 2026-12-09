using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads ordinary same-origin health redirects while keeping authorization and publication checks at their declared endpoints.</summary>
internal static class MonitoringRequest
{
    /// <summary>Sends the fixed application request and transfers ownership of its response to the caller.</summary>
    internal static async Task<HttpResponseMessage> Send(HttpClient client, MonitoringCheck check, CancellationToken token)
    {
        var address = check.Address;
        var health = check.Expectation is MonitoringExpectation.HealthyNotification or MonitoringExpectation.HealthyStandby or MonitoringExpectation.DirectHealth;
        for (var redirects = 0; ; redirects++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.UserAgent.ParseAdd("monitoring-smoke");
            if (check.Expectation == MonitoringExpectation.DeniedPublication)
            {
                request.Method = HttpMethod.Post;
                request.Content = new ByteArrayContent("monitoring-smoke probe"u8.ToArray());
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");
            }

            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            var next = health && redirects < 10 ? Next(address, response) : null;
            if (next is null)
            {
                return response;
            }

            response.Dispose();
            address = next;
        }
    }

    private static Uri? Next(Uri current, HttpResponseMessage response)
    {
        if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            || response.Headers.Location is not { } location || !Uri.TryCreate(current, location, out var next))
        {
            return null;
        }

        return next.UserInfo.Length == 0 && Uri.Compare(current, next, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) == 0 ? next : null;
    }
}
