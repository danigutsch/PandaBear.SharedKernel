namespace SharedKernel.EventSourcing;

/// <summary>Binds one event payload type to its durable type name, JSON metadata and optional read validation.</summary>
internal abstract class EventRegistration
{
    /// <summary>Gets the payload type.</summary>
    public abstract Type PayloadType { get; }

    /// <summary>Gets the durable event type name.</summary>
    public abstract string EventType { get; }

    /// <summary>Serializes a payload of <see cref="PayloadType" />.</summary>
    public abstract string Serialize(object eventData);

    /// <summary>Deserializes and validates a payload.</summary>
    public abstract object Deserialize(string payloadJson);
}
