using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>The <c>consent</c> object of a Measurement Protocol request: the advertising signals of the visitor.</summary>
internal sealed class Ga4Consent
{
    /// <summary>The value of a consent the visitor gave.</summary>
    public const string Granted = "GRANTED";

    /// <summary>The value of a consent the visitor did not give.</summary>
    public const string Denied = "DENIED";

    /// <summary>Gets whether Google may use the visitor's data for advertising.</summary>
    [JsonPropertyName("ad_user_data")]
    public required string AdUserData { get; init; }

    /// <summary>Gets whether Google may personalise advertising for the visitor.</summary>
    [JsonPropertyName("ad_personalization")]
    public required string AdPersonalization { get; init; }
}
