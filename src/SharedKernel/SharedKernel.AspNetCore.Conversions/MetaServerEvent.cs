using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>One server event of the Conversions API.</summary>
internal sealed class MetaServerEvent
{
    /// <summary>The only <c>action_source</c> the target sends.</summary>
    public const string WebsiteActionSource = "website";

    /// <summary>Gets the event name.</summary>
    [JsonPropertyName("event_name")]
    public required string EventName { get; init; }

    /// <summary>Gets when the event happened, in seconds since the Unix epoch.</summary>
    [JsonPropertyName("event_time")]
    public required long EventTime { get; init; }

    /// <summary>Gets the identifier that deduplicates the event with the browser's Pixel event of the same name.</summary>
    [JsonPropertyName("event_id")]
    public required string EventId { get; init; }

    /// <summary>Gets the page where the event happened.</summary>
    [JsonPropertyName("event_source_url")]
    public required string EventSourceUrl { get; init; }

    /// <summary>Gets where the event happened, always <see cref="WebsiteActionSource"/>.</summary>
    [JsonPropertyName("action_source")]
    public string ActionSource { get; } = WebsiteActionSource;

    /// <summary>Gets what Meta matches the event to a person with.</summary>
    [JsonPropertyName("user_data")]
    public required MetaUserData UserData { get; init; }

    /// <summary>Gets the value and currency, when the event has them.</summary>
    [JsonPropertyName("custom_data")]
    public MetaCustomData? CustomData { get; init; }
}
