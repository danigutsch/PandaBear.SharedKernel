using System.Text;

namespace SharedKernel.Messaging.IntegrationEvents;

/// <summary>
/// Refuses to serialize an integration event whose payload is larger than the limit of its contract, so an oversized event fails
/// where it is created and never reaches the outbox.
/// </summary>
public sealed class LimitedIntegrationEventSerializer : IIntegrationEventSerializer
{
    private readonly IIntegrationEventSerializer inner;
    private readonly IntegrationEventPayloadLimits limits;

    /// <summary>Initializes the decorator.</summary>
    /// <param name="inner">The serializer that produces the payload.</param>
    /// <param name="limits">The payload limits.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    public LimitedIntegrationEventSerializer(IIntegrationEventSerializer inner, IntegrationEventPayloadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(limits);
        this.inner = inner;
        this.limits = limits;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The payload exceeds the limit of the event contract. The message names the event type and never the payload.</exception>
    public string Serialize<TIntegrationEvent>(TIntegrationEvent integrationEvent)
        where TIntegrationEvent : IIntegrationEvent
    {
        var payload = inner.Serialize(integrationEvent);
        EnsureFits<TIntegrationEvent>(payload);

        return payload;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The payload exceeds the limit of the event contract. The message names the event type and never the payload.</exception>
    public SerializedIntegrationEventPayload SerializePayload<TIntegrationEvent>(TIntegrationEvent integrationEvent)
        where TIntegrationEvent : IIntegrationEvent
    {
        var serialized = inner.SerializePayload(integrationEvent);
        EnsureFits<TIntegrationEvent>(serialized.Payload);

        return serialized;
    }

    private void EnsureFits<TIntegrationEvent>(string payload)
        where TIntegrationEvent : IIntegrationEvent
    {
        var maximum = limits.GetMaximumBytes(TIntegrationEvent.EventType);
        if (payload.Length > maximum || Encoding.UTF8.GetByteCount(payload) > maximum)
        {
            throw new InvalidOperationException($"The '{TIntegrationEvent.EventType}' integration event payload exceeds the configured byte limit.");
        }
    }
}
