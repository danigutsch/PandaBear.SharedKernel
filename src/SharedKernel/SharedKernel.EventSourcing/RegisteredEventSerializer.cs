namespace SharedKernel.EventSourcing;

/// <summary>
/// Serializes the event payloads that were registered with a <see cref="RegisteredEventSerializerBuilder" />,
/// each under a stable, versioned type name and with its own JSON metadata.
/// </summary>
public sealed class RegisteredEventSerializer : IEventSerializer
{
    private readonly Dictionary<Type, EventRegistration> byType;
    private readonly Dictionary<string, EventRegistration> byName;

    /// <summary>Initializes a serializer for the registrations of a builder.</summary>
    /// <param name="registrations">The registrations; each payload type and each event type name occurs once.</param>
    internal RegisteredEventSerializer(IReadOnlyCollection<EventRegistration> registrations)
    {
        byType = registrations.ToDictionary(static registration => registration.PayloadType);
        byName = registrations.ToDictionary(static registration => registration.EventType, StringComparer.Ordinal);
    }

    /// <summary>Starts the registration of the events that a serializer handles.</summary>
    /// <returns>An empty builder.</returns>
    public static RegisteredEventSerializerBuilder CreateBuilder() => new();

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="eventData" /> is <see langword="null" />.</exception>
    /// <exception cref="NotSupportedException">Thrown when the type of <paramref name="eventData" /> is not registered.</exception>
    public string GetEventType(object eventData) => Find(eventData).EventType;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="eventData" /> is <see langword="null" />.</exception>
    /// <exception cref="NotSupportedException">Thrown when the type of <paramref name="eventData" /> is not registered.</exception>
    public string Serialize(object eventData) => Find(eventData).Serialize(eventData);

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="eventType" /> or <paramref name="payloadJson" /> is blank.</exception>
    /// <exception cref="NotSupportedException">Thrown when <paramref name="eventType" /> is not registered.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the payload is the JSON <c>null</c> literal.</exception>
    /// <exception cref="System.Text.Json.JsonException">Thrown when the payload is not valid JSON for the event, or when the validation registered for the event rejects it.</exception>
    public object Deserialize(string eventType, string payloadJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);

        if (!byName.TryGetValue(eventType, out var registration))
        {
            throw new NotSupportedException($"Event type '{eventType}' is not registered for durable deserialization.");
        }

        return registration.Deserialize(payloadJson);
    }

    private EventRegistration Find(object eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        return byType.TryGetValue(eventData.GetType(), out var registration)
            ? registration
            : throw new NotSupportedException($"Event type '{eventData.GetType().FullName}' is not registered for durable serialization.");
    }
}
