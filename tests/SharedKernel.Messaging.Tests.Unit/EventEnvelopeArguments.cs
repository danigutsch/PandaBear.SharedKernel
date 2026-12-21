namespace SharedKernel.Messaging.Tests.Unit;

/// <summary>Describes the constructor arguments of an <see cref="EventEnvelope"/>; <see cref="Valid"/> is the starting state every argument is acceptable in.</summary>
internal sealed record EventEnvelopeArguments
{
    /// <summary>Gets arguments that the envelope accepts.</summary>
    public static EventEnvelopeArguments Valid { get; } = new();

    /// <summary>Gets the envelope specification name.</summary>
    public string EnvelopeSpec { get; init; } = "test-envelope";

    /// <summary>Gets the envelope specification version.</summary>
    public string EnvelopeSpecVersion { get; init; } = "1.0";

    /// <summary>Gets the event identifier.</summary>
    public string EventId { get; init; } = "event-1";

    /// <summary>Gets the event source.</summary>
    public Uri Source { get; init; } = new("urn:test");

    /// <summary>Gets the event type.</summary>
    public string EventType { get; init; } = "catalog.media.original-stored.v1";

    /// <summary>Gets the event version.</summary>
    public int? EventVersion { get; init; } = 1;

    /// <summary>Gets the payload, which is optional.</summary>
    public string? Payload { get; init; } = "{}";

    /// <summary>Creates the envelope the arguments describe.</summary>
    /// <returns>The envelope.</returns>
    public EventEnvelope Create() => new(
        EnvelopeSpec,
        EnvelopeSpecVersion,
        EventId,
        Source,
        EventType,
        EventVersion,
        TimeProvider.System.GetUtcNow(),
        null,
        "application/json",
        null,
        Payload,
        EventPayloadEncoding.Json,
        null);
}
