namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Represents a durable outbound integration event message waiting for publication.
/// </summary>
internal sealed class IntegrationEventOutboxMessage : EventEnvelope, IIntegrationEventOutboxMessage
{
    /// <summary>Maximum stored length of the last publish error; longer text is truncated.</summary>
    internal const int LastPublishErrorMaxLength = 2000;

    /// <summary>Maximum stored length of the claim owner name; longer names are truncated.</summary>
    internal const int ClaimOwnerMaxLength = 100;

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrationEventOutboxMessage" /> class.
    /// </summary>
    /// <param name="id">The outbox message identifier.</param>
    /// <param name="envelopeSpec">The envelope specification name.</param>
    /// <param name="envelopeSpecVersion">The envelope specification version.</param>
    /// <param name="eventId">The event identifier used for idempotency and tracing.</param>
    /// <param name="source">The event source.</param>
    /// <param name="eventType">The stable event type identifier.</param>
    /// <param name="eventVersion">The optional event contract version.</param>
    /// <param name="time">The time at which the event occurred.</param>
    /// <param name="subject">The optional event subject.</param>
    /// <param name="dataContentType">The optional payload content type.</param>
    /// <param name="dataSchema">The optional payload schema.</param>
    /// <param name="payload">The optional serialized event payload.</param>
    /// <param name="payloadEncoding">The payload encoding.</param>
    /// <param name="extensionAttributesJson">The optional serialized extension attribute object.</param>
    /// <param name="enqueuedAt">The time at which the message was enqueued.</param>
    /// <param name="workflowCorrelationId">The optional application-supplied workflow identity.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="id" /> is empty.</exception>
    public IntegrationEventOutboxMessage(
        Guid id,
        string envelopeSpec,
        string envelopeSpecVersion,
        string eventId,
        Uri source,
        string eventType,
        int? eventVersion,
        DateTimeOffset? time,
        string? subject,
        string? dataContentType,
        Uri? dataSchema,
        string? payload,
        EventPayloadEncoding payloadEncoding,
        string? extensionAttributesJson,
        DateTimeOffset enqueuedAt,
        Guid? workflowCorrelationId = null)
        : base(
            envelopeSpec,
            envelopeSpecVersion,
            eventId,
            source,
            eventType,
            eventVersion,
            time,
            subject,
            dataContentType,
            dataSchema,
            payload,
            payloadEncoding,
            extensionAttributesJson)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Outbox message id must not be empty.", nameof(id));
        }

        Id = id;
        EnqueuedAt = enqueuedAt;
        WorkflowCorrelationId = workflowCorrelationId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrationEventOutboxMessage" /> class for EF Core.
    /// </summary>
    private IntegrationEventOutboxMessage()
    {
    }

    /// <inheritdoc />
    public Guid Id { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset EnqueuedAt { get; private set; }

    /// <summary>The workflow correlation identifier supplied at enqueue, when available.</summary>
    public Guid? WorkflowCorrelationId { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset? PublishedAt { get; private set; }

    /// <inheritdoc />
    public int PublishAttempts { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset? LastPublishAttemptAt { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset? NextPublishAttemptAt { get; private set; }

    /// <inheritdoc />
    public string? LastPublishError { get; private set; }

    /// <summary>Identifier of the publisher instance that currently holds the claim, or null when unclaimed.</summary>
    public string? ClaimedBy { get; private set; }

    /// <summary>When the current claim expires and another publisher may claim the message, or null when unclaimed.</summary>
    public DateTimeOffset? ClaimedUntil { get; private set; }

    int IRetryableMessage.Attempts => PublishAttempts;

    DateTimeOffset? IRetryableMessage.LastAttemptAt => LastPublishAttemptAt;

    DateTimeOffset? IRetryableMessage.NextAttemptAt => NextPublishAttemptAt;

    string? IRetryableMessage.LastError => LastPublishError;

    /// <summary>
    /// Marks the message as published.
    /// </summary>
    /// <param name="publishedAt">The time at which the message was published.</param>
    public void MarkPublished(DateTimeOffset publishedAt)
    {
        PublishedAt = publishedAt;
        LastPublishAttemptAt = publishedAt;
        NextPublishAttemptAt = null;
        LastPublishError = null;
        ClaimedBy = null;
        ClaimedUntil = null;
    }

    /// <summary>
    /// Schedules publication at <paramref name="at"/> under the same event identifier. A published message returns to
    /// pending publication with a fresh attempt count; an unclaimed pending message moves its next attempt. A message
    /// with a relay claim is left unchanged.
    /// </summary>
    /// <param name="at">When the message becomes due for publication.</param>
    /// <returns>What changed.</returns>
    public IntegrationEventRepublishOutcome ScheduleRepublish(DateTimeOffset at)
    {
        if (PublishedAt is not null)
        {
            PublishedAt = null;
            PublishAttempts = 0;
            NextPublishAttemptAt = at;
            LastPublishError = null;
            ClaimedBy = null;
            ClaimedUntil = null;
            return IntegrationEventRepublishOutcome.Republished;
        }

        if (ClaimedBy is not null)
        {
            return IntegrationEventRepublishOutcome.Claimed;
        }

        if (NextPublishAttemptAt == at)
        {
            return IntegrationEventRepublishOutcome.AlreadyScheduled;
        }

        NextPublishAttemptAt = at;
        return IntegrationEventRepublishOutcome.Rescheduled;
    }

    /// <summary>
    /// Marks the message as claimed by a relay until the lease expires, so other relays skip it.
    /// </summary>
    /// <param name="claimedBy">Name of the claiming relay.</param>
    /// <param name="claimedUntil">When the claim lapses.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="claimedBy"/> is <see langword="null"/>, empty, or white-space.</exception>
    public void MarkClaimed(string claimedBy, DateTimeOffset claimedUntil)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(claimedBy);

        ClaimedBy = claimedBy.Length <= ClaimOwnerMaxLength
            ? claimedBy
            : claimedBy[..ClaimOwnerMaxLength];
        ClaimedUntil = claimedUntil;
    }

    /// <summary>
    /// Records a failed publication attempt.
    /// </summary>
    /// <param name="attemptedAt">The attempt time.</param>
    /// <param name="nextAttemptAt">The next retry time.</param>
    /// <param name="error">The failure description.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="error"/> is <see langword="null"/>, empty, or white-space.</exception>
    public void MarkPublishFailed(DateTimeOffset attemptedAt, DateTimeOffset nextAttemptAt, string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);

        PublishAttempts++;
        LastPublishAttemptAt = attemptedAt;
        NextPublishAttemptAt = nextAttemptAt;
        LastPublishError = error;
        ClaimedBy = null;
        ClaimedUntil = null;
    }
}
