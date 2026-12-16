using SharedKernel.Branding.IntegrationEvents;
using SharedKernel.Messaging.IntegrationEvents;

namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>Serializes Branding integration events with the source-generated JSON context.</summary>
internal sealed class BrandingIntegrationEventSerializer : IIntegrationEventSerializer
{
    /// <inheritdoc />
    public string Serialize<TIntegrationEvent>(TIntegrationEvent integrationEvent)
        where TIntegrationEvent : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        return integrationEvent switch
        {
            BrandingSettingsChangedIntegrationEvent brandingSettingsChanged => BrandingEventJson.Serialize(brandingSettingsChanged),
            _ => throw new NotSupportedException(
                $"Integration event type '{integrationEvent.GetType().FullName}' is not registered for Branding serialization."),
        };
    }
}
