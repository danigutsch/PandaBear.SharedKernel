using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text.Json;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Builds the HTTP request that carries a batch of server events to Meta's Conversions API.</summary>
internal static class MetaMessage
{
    private static readonly Uri GraphAddress = new("https://graph.facebook.com/");

    /// <summary>Creates the <c>POST</c> of <paramref name="chunk"/> to the events address of the dataset.</summary>
    /// <param name="graphApiVersion">The Graph API version of the address.</param>
    /// <param name="connection">The dataset id and access token.</param>
    /// <param name="chunk">The events to send.</param>
    /// <returns>The message, which the caller disposes.</returns>
    public static HttpRequestMessage Create(string graphApiVersion, MetaConnection connection, IReadOnlyList<ConversionDelivery> chunk)
    {
        var body = new MetaRequest { Data = chunk.Select(MetaServerEvents.Map).ToArray(), AccessToken = connection.AccessToken };
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, MetaJsonContext.Default.MetaRequest));
        content.Headers.ContentType = new MediaTypeHeaderValue(MediaTypeNames.Application.Json);
        return new HttpRequestMessage(HttpMethod.Post, new Uri(GraphAddress, $"{graphApiVersion}/{connection.DatasetId}/events")) { Content = content };
    }
}
