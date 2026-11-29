using Microsoft.EntityFrameworkCore;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>Reads one stored outbox or transport payload through existing EF Core mappings, within a caller-supplied bound.</summary>
/// <remarks>
/// Each read is one tracking-free statement on the exact identity. The database compares the stored payload length with
/// the bound and returns the body only when it fits, so an oversized body is not transferred. The length counts
/// characters as the database's string length function does; PostgreSQL counts Unicode code points. Metadata is
/// returned separately from the body. Extension attributes, subjects, claim owners and stored error text are not read.
/// Payloads can hold personal data: applications own authorization, audit and the handling of the returned body.
/// </remarks>
public static class IntegrationEventPayloadReader
{
    /// <summary>Reads the payload of one retained outbox row by its exact event identifier, including after publication.</summary>
    /// <param name="dbContext">A context with the outbox storage mapping.</param>
    /// <param name="eventId">The exact envelope identifier stored by the producer.</param>
    /// <param name="maxPayloadLength">The largest stored payload length, in characters, to return; zero or more.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The metadata and body, the metadata with <see cref="IntegrationEventPayloadReadStatus.TooLarge"/>, or
    /// <see cref="IntegrationEventPayloadReadStatus.NotFound"/> when the row is absent or purged.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="dbContext"/> or <paramref name="eventId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="eventId"/> is empty or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxPayloadLength"/> is negative.</exception>
    public static async Task<IntegrationEventPayloadRead> ReadOutbox(
        DbContext dbContext, string eventId, int maxPayloadLength, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        ArgumentOutOfRangeException.ThrowIfNegative(maxPayloadLength);

        var row = await dbContext.Set<IntegrationEventOutboxMessage>()
            .AsNoTracking()
            .Where(message => message.EventId == eventId)
            .Select(message => new BoundedPayload
            {
                Metadata = new IntegrationEventPayloadMetadata
                {
                    StorageId = message.Id,
                    EventId = message.EventId,
                    EventType = message.EventType,
                    WorkflowCorrelationId = message.WorkflowCorrelationId,
                    RecordedAt = message.EnqueuedAt,
                    DataContentType = message.DataContentType,
                    PayloadEncoding = message.PayloadEncoding,
                    PayloadLength = message.Payload == null ? null : (int?)message.Payload.Length,
                },
                Payload = message.Payload != null && message.Payload.Length <= maxPayloadLength ? message.Payload : null,
            })
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
        return ToResult(row, maxPayloadLength);
    }

    /// <summary>Reads the payload of one unprocessed transport row for one consumer, including a poisoned row.</summary>
    /// <param name="dbContext">A context with the transport storage mapping.</param>
    /// <param name="consumerName">The exact consumer name.</param>
    /// <param name="eventId">The exact envelope identifier.</param>
    /// <param name="maxPayloadLength">The largest stored payload length, in characters, to return; zero or more.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The metadata and body, the metadata with <see cref="IntegrationEventPayloadReadStatus.TooLarge"/>, or
    /// <see cref="IntegrationEventPayloadReadStatus.NotFound"/> when the row is absent, purged or already processed.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="dbContext"/>, <paramref name="consumerName"/> or <paramref name="eventId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="consumerName"/> or <paramref name="eventId"/> is empty or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxPayloadLength"/> is negative.</exception>
    public static async Task<IntegrationEventPayloadRead> ReadTransport(
        DbContext dbContext, string consumerName, string eventId, int maxPayloadLength, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        ArgumentOutOfRangeException.ThrowIfNegative(maxPayloadLength);

        var row = await dbContext.Set<IntegrationEventTransportMessage>()
            .AsNoTracking()
            .Where(message => message.ConsumerName == consumerName
                && message.EventId == eventId
                && message.ProcessedAt == null)
            .Select(message => new BoundedPayload
            {
                Metadata = new IntegrationEventPayloadMetadata
                {
                    StorageId = message.Id,
                    EventId = message.EventId,
                    EventType = message.EventType,
                    WorkflowCorrelationId = message.WorkflowCorrelationId,
                    RecordedAt = message.ReceivedAt,
                    DataContentType = message.DataContentType,
                    PayloadEncoding = message.PayloadEncoding,
                    PayloadLength = message.Payload == null ? null : (int?)message.Payload.Length,
                },
                Payload = message.Payload != null && message.Payload.Length <= maxPayloadLength ? message.Payload : null,
            })
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
        return ToResult(row, maxPayloadLength);
    }

    private static IntegrationEventPayloadRead ToResult(BoundedPayload? row, int maxPayloadLength)
    {
        if (row is null)
        {
            return IntegrationEventPayloadRead.NotFound;
        }

        return row.Metadata.PayloadLength > maxPayloadLength
            ? IntegrationEventPayloadRead.TooLarge(row.Metadata)
            : IntegrationEventPayloadRead.Found(row.Metadata, row.Payload);
    }
}
