namespace SharedKernel.Messaging.Protobuf.Tests.Unit;

/// <summary>Creates envelopes the way the outbox records them.</summary>
internal static class ProtobufEnvelopes
{
    /// <summary>Creates the envelope for an event serialized with <see cref="ProtobufIntegrationEventSerializer"/>.</summary>
    /// <param name="integrationEvent">The event.</param>
    /// <returns>An envelope with a Base64 payload and the <c>application/protobuf</c> content type.</returns>
    public static EventEnvelope ForProtobuf(TourCreated integrationEvent)
    {
        var payload = new ProtobufIntegrationEventSerializer().SerializePayload(integrationEvent);
        return Create(TourCreated.EventType, payload.Payload, payload.Encoding, payload.DataContentType);
    }

    /// <summary>Creates a JSON envelope of the event type <c>other.created</c>, which no Protobuf consumer handles.</summary>
    /// <returns>The envelope.</returns>
    public static EventEnvelope OtherJson() =>
        Create("other.created", "{}", EventPayloadEncoding.Json, "application/json");

    /// <summary>Creates a Protobuf envelope of the event type <c>unknown.created</c>, which no consumer is registered for.</summary>
    /// <returns>The envelope.</returns>
    public static EventEnvelope UnknownProtobuf() =>
        Create("unknown.created", "CgA=", EventPayloadEncoding.Base64, ProtobufContentTypes.Payload);

    /// <summary>Creates a <see cref="TourCreated"/> envelope whose Protobuf payload is truncated.</summary>
    /// <returns>The envelope.</returns>
    public static EventEnvelope CorruptTourCreated() =>
        Create(TourCreated.EventType, Convert.ToBase64String([0x0A, 0x7F]), EventPayloadEncoding.Base64, ProtobufContentTypes.Payload);

    /// <summary>Creates an envelope with the given type, payload, encoding, and content type.</summary>
    /// <param name="eventType">The event type.</param>
    /// <param name="payload">The payload text.</param>
    /// <param name="encoding">The payload encoding.</param>
    /// <param name="dataContentType">The payload content type.</param>
    /// <returns>The envelope.</returns>
    public static EventEnvelope Create(string eventType, string payload, EventPayloadEncoding encoding, string dataContentType) =>
        new("cloudevents", "1.0", Guid.NewGuid().ToString("D"), new Uri("urn:test"), eventType, 1, null, null, dataContentType, null, payload, encoding, null);
}
