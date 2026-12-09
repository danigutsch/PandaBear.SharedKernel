using System.Net.Http.Headers;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends the single read requests of a registry client, each with its own deadline, following no redirect, with a bounded body, and answers nothing for a request that got no answer.</summary>
internal sealed class RegistryTransport(HttpClient http, TimeSpan deadline)
{
    /// <summary>Sends one request.</summary>
    /// <param name="method">The method: <c>GET</c> or <c>HEAD</c>.</param>
    /// <param name="url">The absolute URL.</param>
    /// <param name="bearer">The bearer token, or <see langword="null"/>. It is sent and never printed.</param>
    /// <param name="accept">The accepted media types, or <see langword="null"/>.</param>
    /// <param name="maxBody">The largest body to read, or zero to read none.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The reply, or <see langword="null"/> when there was none within the deadline.</returns>
    internal async Task<RegistryReply?> Send(HttpMethod method, Uri url, string? bearer, string? accept, int maxBody, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline);
        try
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("inventory-images", "1"));
            if (accept is not null)
            {
                request.Headers.TryAddWithoutValidation("Accept", accept);
            }

            if (bearer is not null)
            {
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
            }

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            var body = maxBody > 0 ? await BoundedReader.ReadContent(response.Content, maxBody, limit.Token).ConfigureAwait(false) : null;
            return new((int)response.StatusCode, Header(response, "WWW-Authenticate"), Header(response, "Docker-Content-Digest"), Header(response, "ETag"), body);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }

    private static string Header(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() ?? string.Empty : string.Empty;
}
