using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SharedKernel.Branding.IntegrationEvents;

/// <summary>Converts the Branding settings event to and from its stable JSON wire shape.</summary>
public static class BrandingEventJson
{
    /// <summary>
    /// Gets the source-generated JSON type info of the event, for consumers that serialize it with their own
    /// <see cref="JsonSerializerOptions"/> or describe its schema, instead of copying the event into an application context.
    /// </summary>
    public static JsonTypeInfo<BrandingSettingsChangedIntegrationEvent> TypeInfo =>
        BrandingIntegrationEventJsonContext.Default.BrandingSettingsChangedIntegrationEvent;

    /// <summary>
    /// Gets a resolver that knows the event, to chain into the <see cref="JsonSerializerOptions.TypeInfoResolver"/> of a
    /// consumer with <see cref="JsonTypeInfoResolver.Combine(IJsonTypeInfoResolver[])"/>.
    /// </summary>
    public static IJsonTypeInfoResolver TypeInfoResolver => BrandingIntegrationEventJsonContext.Default;

    /// <summary>Serializes an event and rejects one that exceeds the logo or payload budget.</summary>
    /// <param name="integrationEvent">The event to serialize.</param>
    /// <returns>The JSON payload.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="integrationEvent"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The logo or the payload exceeds its budget.</exception>
    public static string Serialize(BrandingSettingsChangedIntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (integrationEvent.LogoContent is { Length: > BrandingEventLimits.MaxLogoBytes })
        {
            throw new InvalidOperationException("The Branding event logo exceeds the configured byte limit.");
        }

        var payload = JsonSerializer.Serialize(
            integrationEvent, BrandingIntegrationEventJsonContext.Default.BrandingSettingsChangedIntegrationEvent);
        BrandingEventLimits.EnsurePayloadFits(payload);
        return payload;
    }

    /// <summary>Reads an event from its JSON payload.</summary>
    /// <param name="payload">The JSON payload.</param>
    /// <returns>The event, or <see langword="null"/> when the payload holds the JSON value null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The payload is not a valid Branding event.</exception>
    public static BrandingSettingsChangedIntegrationEvent? Deserialize(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        return JsonSerializer.Deserialize(
            payload, BrandingIntegrationEventJsonContext.Default.BrandingSettingsChangedIntegrationEvent);
    }
}
