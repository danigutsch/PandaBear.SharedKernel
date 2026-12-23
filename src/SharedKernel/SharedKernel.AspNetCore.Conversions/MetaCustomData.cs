using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>The <c>custom_data</c> of a server event: the value and its currency.</summary>
internal sealed class MetaCustomData
{
    /// <summary>Gets the monetary value.</summary>
    [JsonPropertyName("value")]
    public required decimal Value { get; init; }

    /// <summary>Gets the ISO 4217 currency code.</summary>
    [JsonPropertyName("currency")]
    public required string Currency { get; init; }
}
