using Microsoft.EntityFrameworkCore;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Republishes and purges retained outbox messages by event identifier for an operator workflow.
/// </summary>
/// <remarks>
/// Each change loads the row through the supplied context, applies it, and saves the context, so other changes the
/// caller tracks on the same context commit with it. Applications own authorization, audit, confirmation and the
/// serialization of concurrent operator requests. A relay that claims the row between the read and the save makes the
/// save fail with <see cref="DbUpdateConcurrencyException"/>.
/// </remarks>
public static class IntegrationEventOutboxControl
{
    /// <summary>
    /// Schedules an outbox message for publication at <paramref name="at"/> under the same event identifier and storage row.
    /// </summary>
    /// <remarks>
    /// A published message is terminal and returns to pending publication with a fresh attempt count, unless the context
    /// also maps transport storage and still holds a delivery for the event; a PostgreSQL transport producer would then
    /// add a second delivery that its unique consumer and event index rejects. Purge such a terminal delivery first. An
    /// unclaimed pending message, including a scheduled retry, moves its next attempt and keeps its attempt history. A
    /// pending message that a relay has claimed is not changed. Repeating the call with the same time on the resulting
    /// pending row reports <see cref="IntegrationEventRepublishOutcome.AlreadyScheduled"/> and writes nothing.
    /// </remarks>
    /// <param name="dbContext">A context with the outbox storage mapping.</param>
    /// <param name="eventId">The exact envelope identifier stored by the producer.</param>
    /// <param name="at">When the message becomes due; it is stored in UTC.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>What changed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="dbContext"/> or <paramref name="eventId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="eventId"/> is empty or blank.</exception>
    public static async Task<IntegrationEventRepublishOutcome> ScheduleRepublish(
        DbContext dbContext, string eventId, DateTimeOffset at, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);

        var message = await dbContext.Set<IntegrationEventOutboxMessage>()
            .SingleOrDefaultAsync(candidate => candidate.EventId == eventId, ct)
            .ConfigureAwait(false);
        if (message is null)
        {
            return IntegrationEventRepublishOutcome.NotFound;
        }

        if (message.PublishedAt is not null && await HasTransportDelivery(dbContext, eventId, ct).ConfigureAwait(false))
        {
            return IntegrationEventRepublishOutcome.DeliveryRetained;
        }

        var outcome = message.ScheduleRepublish(at.ToUniversalTime());
        if (outcome is IntegrationEventRepublishOutcome.Republished or IntegrationEventRepublishOutcome.Rescheduled)
        {
            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return outcome;
    }

    /// <summary>Deletes a published outbox message, the outbox's only terminal state, and saves the change.</summary>
    /// <remarks>
    /// A pending message, including a scheduled retry, is not changed. A repeated call after a successful purge reports
    /// <see cref="IntegrationEventPurgeOutcome.NotFound"/>.
    /// </remarks>
    /// <param name="dbContext">A context with the outbox storage mapping.</param>
    /// <param name="eventId">The exact envelope identifier stored by the producer.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>What changed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="dbContext"/> or <paramref name="eventId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="eventId"/> is empty or blank.</exception>
    public static async Task<IntegrationEventPurgeOutcome> PurgePublished(DbContext dbContext, string eventId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);

        var messages = dbContext.Set<IntegrationEventOutboxMessage>();
        var message = await messages
            .SingleOrDefaultAsync(candidate => candidate.EventId == eventId, ct)
            .ConfigureAwait(false);
        if (message is null)
        {
            return IntegrationEventPurgeOutcome.NotFound;
        }

        if (message.PublishedAt is null)
        {
            return IntegrationEventPurgeOutcome.NotTerminal;
        }

        messages.Remove(message);
        await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        return IntegrationEventPurgeOutcome.Purged;
    }

    private static async Task<bool> HasTransportDelivery(DbContext dbContext, string eventId, CancellationToken ct) =>
        await (dbContext.Model.FindEntityType(typeof(IntegrationEventTransportMessage)) is null
            ? Task.FromResult(false)
            : dbContext.Set<IntegrationEventTransportMessage>().AnyAsync(message => message.EventId == eventId, ct)).ConfigureAwait(false);
}
