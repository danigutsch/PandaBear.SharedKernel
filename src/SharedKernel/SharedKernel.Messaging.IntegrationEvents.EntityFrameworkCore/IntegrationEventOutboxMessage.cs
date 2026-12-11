namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Represents a durable outbound integration event message waiting for publication.
/// </summary>
internal sealed class IntegrationEventOutboxMessage : IIntegrationEventOutboxMessage
{
    /// <summary>Maximum stored length of the last publish error; longer text is truncated.</summary>
    internal const int LastPublishErrorMaxLength = 2000;

    /// <summary>Maximum stored length of the claim owner name; longer names are truncated.</summary>
    internal const int ClaimOwnerMaxLength = 100;

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrationEventOutboxMessage" /> class.
    /// </summary>
    /// <param name="id">The outbox message identifier.</param>
    /// <param name="envelope">The event envelope whose fields the message stores.</param>
    /// <param name="enqueuedAt">The time at which the message was enqueued.</param>
    /// <param name="workflowCorrelationId">The optional application-supplied workflow identity.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="id" /> is empty.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="envelope" /> is <see langword="null"/>.</exception>
    public IntegrationEventOutboxMessage(
        Guid id,
        EventEnvelope envelope,
        DateTimeOffset enqueuedAt,
        Guid? workflowCorrelationId = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Outbox message id must not be empty.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(envelope);

        Id = id;
        EnvelopeSpec = envelope.EnvelopeSpec;
        EnvelopeSpecVersion = envelope.EnvelopeSpecVersion;
        EventId = envelope.EventId;
        Source = envelope.Source;
        EventType = envelope.EventType;
        EventVersion = envelope.EventVersion;
        Time = envelope.Time;
        Subject = envelope.Subject;
        DataContentType = envelope.DataContentType;
        DataSchema = envelope.DataSchema;
        Payload = envelope.Payload;
        PayloadEncoding = envelope.PayloadEncoding;
        ExtensionAttributesJson = envelope.ExtensionAttributesJson;
        EnqueuedAt = enqueuedAt;
        WorkflowCorrelationId = workflowCorrelationId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrationEventOutboxMessage" /> class for EF Core.
    /// </summary>
    private IntegrationEventOutboxMessage()
    {
        EnvelopeSpec = string.Empty;
        EnvelopeSpecVersion = string.Empty;
        EventId = string.Empty;
        Source = new Uri("urn:empty");
        EventType = string.Empty;
    }

    /// <inheritdoc />
    public Guid Id { get; private set; }

    /// <summary>Gets the envelope specification name. Stored in its own column.</summary>
    public string EnvelopeSpec { get; private set; }

    /// <summary>Gets the envelope specification version. Stored in its own column.</summary>
    public string EnvelopeSpecVersion { get; private set; }

    /// <summary>Gets the event identifier used for idempotency and tracing. Stored in its own column.</summary>
    public string EventId { get; private set; }

    /// <summary>Gets the event source. Stored in its own column.</summary>
    public Uri Source { get; private set; }

    /// <summary>Gets the stable event type identifier. Stored in its own column.</summary>
    public string EventType { get; private set; }

    /// <summary>Gets the optional event contract version. Stored in its own column.</summary>
    public int? EventVersion { get; private set; }

    /// <summary>Gets the time at which the event occurred. Stored in its own column.</summary>
    public DateTimeOffset? Time { get; private set; }

    /// <summary>Gets the optional event subject. Stored in its own column.</summary>
    public string? Subject { get; private set; }

    /// <summary>Gets the optional payload content type. Stored in its own column.</summary>
    public string? DataContentType { get; private set; }

    /// <summary>Gets the optional payload schema. Stored in its own column.</summary>
    public Uri? DataSchema { get; private set; }

    /// <summary>Gets the optional serialized event payload. Stored in its own column.</summary>
    public string? Payload { get; private set; }

    /// <summary>Gets the payload encoding. Stored in its own column.</summary>
    public EventPayloadEncoding PayloadEncoding { get; private set; }

    /// <summary>Gets the optional serialized extension attribute object. Stored in its own column.</summary>
    public string? ExtensionAttributesJson { get; private set; }

    /// <summary>
    /// Gets the event envelope the message holds, built from its stored columns.
    /// </summary>
    public EventEnvelope Envelope => new(
        EnvelopeSpec,
        EnvelopeSpecVersion,
        EventId,
        Source,
        EventType,
        EventVersion,
        Time,
        Subject,
        DataContentType,
        DataSchema,
        Payload,
        PayloadEncoding,
        ExtensionAttributesJson);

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
