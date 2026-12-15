using System.Text.Json.Serialization.Metadata;

namespace SharedKernel.EventSourcing;

/// <summary>
/// Collects the events that a <see cref="RegisteredEventSerializer" /> handles.
/// </summary>
public sealed class RegisteredEventSerializerBuilder
{
    private readonly List<EventRegistration> registrations = [];

    /// <summary>Initializes an empty builder.</summary>
    internal RegisteredEventSerializerBuilder()
    {
    }

    /// <summary>Registers an event payload under a durable type name.</summary>
    /// <typeparam name="TEvent">The payload type. Registration is by exact type, so a derived type needs its own entry.</typeparam>
    /// <param name="eventType">The stable, versioned event type name stored with every event.</param>
    /// <param name="typeInfo">The JSON metadata of the payload, from a source-generated context for trimming and NativeAOT.</param>
    /// <param name="validateOnRead">
    /// An optional check that runs after a payload is read and throws <see cref="System.Text.Json.JsonException" /> to reject it,
    /// for an invariant that the payload type does not enforce while it deserializes.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="eventType" /> is blank, or the type or the name is already registered.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="typeInfo" /> is <see langword="null" />.</exception>
    public RegisteredEventSerializerBuilder Add<TEvent>(
        string eventType,
        JsonTypeInfo<TEvent> typeInfo,
        Action<TEvent>? validateOnRead = null)
        where TEvent : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentNullException.ThrowIfNull(typeInfo);
        if (registrations.Any(registration => registration.PayloadType == typeof(TEvent)))
        {
            throw new ArgumentException($"Event payload '{typeof(TEvent).FullName}' is already registered.", nameof(eventType));
        }

        if (registrations.Any(registration => string.Equals(registration.EventType, eventType, StringComparison.Ordinal)))
        {
            throw new ArgumentException($"Event type '{eventType}' is already registered.", nameof(eventType));
        }

        registrations.Add(new EventRegistration<TEvent>(eventType, typeInfo, validateOnRead));

        return this;
    }

    /// <summary>Creates the serializer for the registered events.</summary>
    /// <returns>A serializer that is safe to share between threads.</returns>
    public RegisteredEventSerializer Build() => new([.. registrations]);
}
