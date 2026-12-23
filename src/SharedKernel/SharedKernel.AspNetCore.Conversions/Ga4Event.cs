using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>One event of a Measurement Protocol request.</summary>
internal sealed class Ga4Event
{
    /// <summary>Gets the event name, at most 40 characters.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Gets when the event happened, in microseconds since the Unix epoch.</summary>
    [JsonPropertyName("timestamp_micros")]
    public required long TimestampMicros { get; init; }

    /// <summary>Gets the parameters.</summary>
    [JsonPropertyName("params")]
    public required Ga4EventParameters Parameters { get; init; }
}
