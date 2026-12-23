using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text.Json;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Builds the HTTP request that carries one Measurement Protocol request to the collection address.</summary>
internal static class Ga4Message
{
    /// <summary>Creates the <c>POST</c> of <paramref name="request"/> with the connection's measurement id and API secret in the query.</summary>
    /// <param name="endpoint">The collection address.</param>
    /// <param name="connection">The measurement id and API secret.</param>
    /// <param name="request">The request body.</param>
    /// <returns>The message, which the caller disposes.</returns>
    public static HttpRequestMessage Create(Uri endpoint, Ga4Connection connection, Ga4Request request)
    {
        var address = new UriBuilder(endpoint)
        {
            Query = $"measurement_id={Uri.EscapeDataString(connection.MeasurementId)}&api_secret={Uri.EscapeDataString(connection.ApiSecret)}",
        };
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(request, Ga4JsonContext.Default.Ga4Request));
        content.Headers.ContentType = new MediaTypeHeaderValue(MediaTypeNames.Application.Json);
        return new HttpRequestMessage(HttpMethod.Post, address.Uri) { Content = content };
    }
}
