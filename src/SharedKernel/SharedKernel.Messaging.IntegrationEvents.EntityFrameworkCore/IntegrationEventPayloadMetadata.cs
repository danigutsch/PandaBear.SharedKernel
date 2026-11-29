namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>Envelope metadata read alongside a stored payload, kept separate from the body.</summary>
public sealed class IntegrationEventPayloadMetadata
{
    /// <summary>Gets the durable storage-row identifier.</summary>
    public required Guid StorageId { get; init; }

    /// <summary>Gets the envelope identifier used by the producer.</summary>
    public required string EventId { get; init; }

    /// <summary>Gets the envelope's stable event type.</summary>
    public required string EventType { get; init; }

    /// <summary>Gets the optional workflow correlation identifier.</summary>
    public Guid? WorkflowCorrelationId { get; init; }

    /// <summary>Gets when the row was recorded in the outbox or transport.</summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>Gets the stored payload media type, when recorded.</summary>
    public required string? DataContentType { get; init; }

    /// <summary>Gets how the stored payload text is encoded.</summary>
    public required EventPayloadEncoding PayloadEncoding { get; init; }

    /// <summary>
    /// Gets the stored payload length in characters as the database counts them, or <see langword="null"/> when the
    /// row stores no payload.
    /// </summary>
    public required int? PayloadLength { get; init; }
}
