namespace SharedKernel.Messaging.IntegrationEvents.Tests.Component;

/// <summary>A serializer that returns one payload for every event and counts its calls.</summary>
/// <param name="payload">The payload to return.</param>
internal sealed class FixedPayloadIntegrationEventSerializer(string payload) : IIntegrationEventSerializer
{
    /// <summary>Gets how many times the serializer was called.</summary>
    public int Calls { get; private set; }

    /// <inheritdoc />
    public string Serialize<TIntegrationEvent>(TIntegrationEvent integrationEvent)
        where TIntegrationEvent : IIntegrationEvent
    {
        Calls++;

        return payload;
    }
}
