using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>The body of a Measurement Protocol request: the events of one browser with the same user data, at most 25.</summary>
internal sealed class Ga4Request
{
    /// <summary>The most events one request may carry.</summary>
    public const int MaximumEvents = 25;

    /// <summary>Gets the browser's client id.</summary>
    [JsonPropertyName("client_id")]
    public required string ClientId { get; init; }

    /// <summary>Gets the advertising signals of the visitor.</summary>
    [JsonPropertyName("consent")]
    public required Ga4Consent Consent { get; init; }

    /// <summary>Gets the hashed user-provided data that every event of the request shares, or <see langword="null"/> to send none.</summary>
    [JsonPropertyName("user_data")]
    public Ga4UserData? UserData { get; init; }

    /// <summary>Gets the events.</summary>
    [JsonPropertyName("events")]
    public required IReadOnlyList<Ga4Event> Events { get; init; }
}
