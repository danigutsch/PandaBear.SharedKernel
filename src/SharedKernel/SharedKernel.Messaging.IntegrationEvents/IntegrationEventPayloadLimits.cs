namespace SharedKernel.Messaging.IntegrationEvents;

/// <summary>
/// Sets the largest serialized payload, in UTF-8 bytes, that a durable integration event may have: one default and optionally
/// another limit for individual event contracts.
/// </summary>
public sealed class IntegrationEventPayloadLimits
{
    private readonly Dictionary<string, int> perEvent = new(StringComparer.Ordinal);

    /// <summary>Initializes the limits with a default.</summary>
    /// <param name="defaultMaximumBytes">The largest payload, in UTF-8 bytes, of an event without its own limit.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="defaultMaximumBytes"/> is less than one.</exception>
    public IntegrationEventPayloadLimits(int defaultMaximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(defaultMaximumBytes, 1);
        DefaultMaximumBytes = defaultMaximumBytes;
    }

    /// <summary>Gets the largest payload, in UTF-8 bytes, of an event without its own limit.</summary>
    public int DefaultMaximumBytes { get; }

    /// <summary>Sets the limit of one event contract, replacing an earlier limit for it.</summary>
    /// <typeparam name="TIntegrationEvent">The event contract.</typeparam>
    /// <param name="maximumBytes">The largest payload, in UTF-8 bytes.</param>
    /// <returns>These limits.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maximumBytes"/> is less than one.</exception>
    public IntegrationEventPayloadLimits For<TIntegrationEvent>(int maximumBytes)
        where TIntegrationEvent : IIntegrationEvent
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumBytes, 1);
        perEvent[TIntegrationEvent.EventType] = maximumBytes;

        return this;
    }

    /// <summary>Gets the limit that applies to an event type.</summary>
    /// <param name="eventType">The stable event type identifier.</param>
    /// <returns>The event's own limit, or the default.</returns>
    public int GetMaximumBytes(string eventType) => perEvent.GetValueOrDefault(eventType, DefaultMaximumBytes);
}
