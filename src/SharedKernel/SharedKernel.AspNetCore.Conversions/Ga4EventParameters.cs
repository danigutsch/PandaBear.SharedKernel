using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>The parameters of an event: three, far below the limit of 25 per event.</summary>
internal sealed class Ga4EventParameters
{
    /// <summary>Gets the monetary value.</summary>
    [JsonPropertyName("value")]
    public decimal? Value { get; init; }

    /// <summary>Gets the currency of the value.</summary>
    [JsonPropertyName("currency")]
    public string? Currency { get; init; }

    /// <summary>Gets the identifier that deduplicates the event.</summary>
    [JsonPropertyName("event_id")]
    public required string EventId { get; init; }
}
