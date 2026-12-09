using Microsoft.EntityFrameworkCore;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Inspects, releases and purges transport messages that exhausted their consume attempts. Call it from an audited
/// operator workflow; it does not record who replayed or purged a message.
/// </summary>
public static class IntegrationEventTransportPoison
{
    /// <summary>Counts poisoned messages for one consumer.</summary>
    /// <param name="dbContext">The context that maps the transport table.</param>
    /// <param name="consumerName">The consumer name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <typeparam name="TContext">The transport context type.</typeparam>
    /// <returns>The number of poisoned messages.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="consumerName"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="dbContext"/> is <see langword="null"/>.</exception>
    public static async Task<int> CountPoisoned<TContext>(TContext dbContext, string consumerName, CancellationToken ct)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);

        return await dbContext.Set<IntegrationEventTransportMessage>()
            .CountAsync(message => message.ConsumerName == consumerName && message.PoisonedAt != null, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns one poisoned message to ordinary delivery with a fresh attempt budget and saves the change.
    /// </summary>
    /// <param name="dbContext">The context that maps the transport table.</param>
    /// <param name="consumerName">The consumer name.</param>
    /// <param name="eventId">The envelope event identifier.</param>
    /// <param name="releasedAt">When the message becomes claimable again.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <typeparam name="TContext">The transport context type.</typeparam>
    /// <returns><see langword="true" /> when a poisoned message was released.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="consumerName"/> or <paramref name="eventId"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="dbContext"/> is <see langword="null"/>.</exception>
    public static async Task<bool> ReleasePoisoned<TContext>(
        TContext dbContext,
        string consumerName,
        string eventId,
        DateTimeOffset releasedAt,
        CancellationToken ct)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);

        var message = await dbContext.Set<IntegrationEventTransportMessage>()
            .SingleOrDefaultAsync(
                candidate => candidate.ConsumerName == consumerName
                             && candidate.EventId == eventId
                             && candidate.PoisonedAt != null,
                ct)
            .ConfigureAwait(false);
        if (message is null)
        {
            return false;
        }

        message.ReleaseFromPoison(releasedAt);
        await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>Deletes one poisoned message for one consumer and saves the change.</summary>
    /// <remarks>
    /// Only a poisoned message is terminal. A pending, retrying or processed message is not changed, and the same event
    /// for other consumers is never affected. A repeated call after a successful purge reports
    /// <see cref="IntegrationEventPurgeOutcome.NotFound"/>. The save commits other changes the caller tracks on the same
    /// context. Applications own authorization, audit, confirmation and the serialization of concurrent operator requests.
    /// </remarks>
    /// <param name="dbContext">A context with the transport storage mapping.</param>
    /// <param name="consumerName">The exact consumer name.</param>
    /// <param name="eventId">The envelope event identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>What changed.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="consumerName"/> or <paramref name="eventId"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="dbContext"/> is <see langword="null"/>.</exception>
    public static async Task<IntegrationEventPurgeOutcome> PurgePoisoned(
        DbContext dbContext, string consumerName, string eventId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);

        var messages = dbContext.Set<IntegrationEventTransportMessage>();
        var message = await messages
            .SingleOrDefaultAsync(candidate => candidate.ConsumerName == consumerName && candidate.EventId == eventId, ct)
            .ConfigureAwait(false);
        if (message is null)
        {
            return IntegrationEventPurgeOutcome.NotFound;
        }

        if (message.PoisonedAt is null)
        {
            return IntegrationEventPurgeOutcome.NotTerminal;
        }

        messages.Remove(message);
        await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        return IntegrationEventPurgeOutcome.Purged;
    }
}
