using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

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

/// <summary>The typed registration of one event payload.</summary>
/// <typeparam name="TEvent">The payload type.</typeparam>
internal sealed class EventRegistration<TEvent>(string eventType, JsonTypeInfo<TEvent> typeInfo, Action<TEvent>? validate)
    : EventRegistration
    where TEvent : class
{
    /// <inheritdoc />
    public override Type PayloadType => typeof(TEvent);

    /// <inheritdoc />
    public override string EventType { get; } = eventType;

    /// <inheritdoc />
    public override string Serialize(object eventData) => JsonSerializer.Serialize((TEvent)eventData, typeInfo);

    /// <inheritdoc />
    public override object Deserialize(string payloadJson)
    {
        var payload = JsonSerializer.Deserialize(payloadJson, typeInfo)
            ?? throw new InvalidOperationException($"Event payload for '{EventType}' was empty.");
        validate?.Invoke(payload);

        return payload;
    }
}
