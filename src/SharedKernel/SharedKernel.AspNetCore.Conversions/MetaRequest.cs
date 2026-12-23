using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// The body of a Conversions API request: the events and the access token. The token travels in the body, not in the address, so no
/// address in a log or trace carries it.
/// </summary>
internal sealed class MetaRequest
{
    /// <summary>Gets the events, at most 1000.</summary>
    [JsonPropertyName("data")]
    public required IReadOnlyList<MetaServerEvent> Data { get; init; }

    /// <summary>Gets the access token.</summary>
    [JsonPropertyName("access_token")]
    public required string AccessToken { get; init; }
}
