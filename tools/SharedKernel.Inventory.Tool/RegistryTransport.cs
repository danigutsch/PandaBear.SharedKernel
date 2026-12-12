using System.Net.Http.Headers;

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

        return await OperatorHttp.TrySend(http, request, deadline, _ => maxBody > 0 ? maxBody : null,
            static (response, body) => new RegistryReply((int)response.StatusCode, Header(response, "WWW-Authenticate"), Header(response, "Docker-Content-Digest"), Header(response, "ETag"), body), ct).ConfigureAwait(false);
    }

    private static string Header(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() ?? string.Empty : string.Empty;
}
