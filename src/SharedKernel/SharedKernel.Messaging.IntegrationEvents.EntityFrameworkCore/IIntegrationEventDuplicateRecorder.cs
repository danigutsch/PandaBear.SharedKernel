using SharedKernel.Idempotency;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>Records completed duplicate deliveries of integration events, so an operator can see which events arrive twice.</summary>
public interface IIntegrationEventDuplicateRecorder
{
    /// <summary>Records the duplicate while its original completed operation is retained.</summary>
    /// <param name="inboxScope">The scope used by the original inbox operation.</param>
    /// <param name="eventId">The immutable integration event identifier.</param>
    /// <param name="observedAt">The time the completed delivery was observed.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns><see langword="true"/> when the duplicate was recorded; <see langword="false"/> when the scope is not registered or the original operation is not retained.</returns>
    Task<bool> Record(IdempotencyScope inboxScope, Guid eventId, DateTimeOffset observedAt, CancellationToken ct);
}
