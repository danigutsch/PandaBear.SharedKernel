using System.Text.Json;

namespace SharedKernel.Branding.IntegrationEvents;

/// <summary>Converts the Branding settings event to and from its stable JSON wire shape.</summary>
public static class BrandingEventJson
{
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
