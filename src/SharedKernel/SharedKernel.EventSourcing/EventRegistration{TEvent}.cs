using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SharedKernel.EventSourcing;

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
