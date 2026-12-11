namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Represents a durable integration-event transport message for one consumer.
/// </summary>
internal sealed class IntegrationEventTransportMessage : IIntegrationEventInboxMessage
{
    /// <summary>Maximum stored length of the last consume error; longer text is truncated.</summary>
    internal const int LastConsumeErrorMaxLength = 2000;

    /// <summary>Maximum stored length of the claim owner name; longer names are truncated.</summary>
    internal const int ClaimOwnerMaxLength = 100;

    /// <summary>Maximum stored length of the consumer name.</summary>
    internal const int ConsumerNameMaxLength = 200;

    /// <summary>
    /// Creates a transport message that wraps the received envelope for one consumer.
    /// </summary>
    /// <param name="id">Identifier of the transport row.</param>
    /// <param name="consumerName">Name of the consumer the message is addressed to.</param>
    /// <param name="envelope">The received envelope whose fields the message stores.</param>
    /// <param name="receivedAt">When the message was stored.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is empty, or <paramref name="consumerName"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="envelope"/> is <see langword="null"/>.</exception>
    public IntegrationEventTransportMessage(
        Guid id,
        string consumerName,
        EventEnvelope envelope,
        DateTimeOffset receivedAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Transport message id must not be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        ArgumentNullException.ThrowIfNull(envelope);

        Id = id;
        ConsumerName = consumerName.Length <= ConsumerNameMaxLength
            ? consumerName
            : consumerName[..ConsumerNameMaxLength];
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
        ReceivedAt = receivedAt;
        WorkflowCorrelationId = WorkflowCorrelationExtension.Read(envelope.ExtensionAttributesJson);
    }

    private IntegrationEventTransportMessage()
    {
        EnvelopeSpec = string.Empty;
        EnvelopeSpecVersion = string.Empty;
        EventId = string.Empty;
        Source = new Uri("urn:empty");
        EventType = string.Empty;
    }

    /// <summary>Identifier of the integration event this message records.</summary>
    public Guid Id { get; private set; }

    /// <summary>Name of the consumer the message is recorded for, truncated to the maximum length.</summary>
    public string ConsumerName { get; private set; } = string.Empty;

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

    /// <summary>When the message was received.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }

    /// <summary>The workflow correlation identifier carried by the envelope, when available.</summary>
    public Guid? WorkflowCorrelationId { get; private set; }

    /// <summary>When the consumer finished processing the message, or null while it is unprocessed.</summary>
    public DateTimeOffset? ProcessedAt { get; private set; }

    /// <summary>Number of times consuming the message has been attempted.</summary>
    public int ConsumeAttempts { get; private set; }

    /// <summary>When the latest consume attempt happened, or null before the first attempt.</summary>
    public DateTimeOffset? LastConsumeAttemptAt { get; private set; }

    /// <summary>Earliest time the next consume attempt may run, or null when none is scheduled.</summary>
    public DateTimeOffset? NextConsumeAttemptAt { get; private set; }

    /// <summary>Full type name of the exception from the latest failed consume attempt, or null when none failed. Exception messages are not stored because they can embed payload or personal data.</summary>
    public string? LastConsumeError { get; private set; }

    /// <summary>
    /// Gets when the message exhausted its consume attempts. Ordinary claims never select a poisoned message.
    /// </summary>
    public DateTimeOffset? PoisonedAt { get; private set; }

    /// <summary>Identifier of the consumer instance that currently holds the claim, or null when unclaimed.</summary>
    public string? ClaimedBy { get; private set; }

    /// <summary>When the current claim expires and another consumer may claim the message, or null when unclaimed.</summary>
    public DateTimeOffset? ClaimedUntil { get; private set; }

    /// <summary>
    /// Marks the message as consumed and clears retry and claim state.
    /// </summary>
    /// <param name="processedAt">When consumption succeeded.</param>
    public void MarkProcessed(DateTimeOffset processedAt)
    {
        ProcessedAt = processedAt;
        LastConsumeAttemptAt = processedAt;
        NextConsumeAttemptAt = null;
        LastConsumeError = null;
        ClaimedBy = null;
        ClaimedUntil = null;
    }

    /// <summary>Records a final failed attempt and moves the message to the poison state.</summary>
    /// <param name="attemptedAt">When the final attempt failed.</param>
    /// <param name="error">The bounded failure description.</param>
    public void MarkPoisoned(DateTimeOffset attemptedAt, string error)
    {
        MarkConsumeFailed(attemptedAt, attemptedAt, error);
        NextConsumeAttemptAt = null;
        PoisonedAt = attemptedAt;
    }

    /// <summary>
    /// Returns a poisoned message to ordinary delivery with a fresh attempt budget, for an audited operator replay.
    /// </summary>
    /// <param name="releasedAt">When the message becomes claimable again.</param>
    /// <exception cref="InvalidOperationException">The message is not poisoned.</exception>
    public void ReleaseFromPoison(DateTimeOffset releasedAt)
    {
        if (PoisonedAt is null)
        {
            throw new InvalidOperationException("Only a poisoned transport message can be released.");
        }

        PoisonedAt = null;
        ConsumeAttempts = 0;
        NextConsumeAttemptAt = releasedAt;
    }

    /// <summary>
    /// Records a failed consume attempt, truncates the error, and releases the claim so the message is retried.
    /// </summary>
    /// <param name="attemptedAt">When the attempt failed.</param>
    /// <param name="nextAttemptAt">When the message becomes eligible again.</param>
    /// <param name="error">The failure description.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="error"/> is <see langword="null"/>, empty, or white-space.</exception>
    public void MarkConsumeFailed(DateTimeOffset attemptedAt, DateTimeOffset nextAttemptAt, string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);

        ConsumeAttempts++;
        LastConsumeAttemptAt = attemptedAt;
        NextConsumeAttemptAt = nextAttemptAt;
        LastConsumeError = error.Length <= LastConsumeErrorMaxLength
            ? error
            : error[..LastConsumeErrorMaxLength];
        ClaimedBy = null;
        ClaimedUntil = null;
    }

    /// <summary>
    /// Records a consume attempt that the consumer deferred and releases the claim until the next attempt. The attempt
    /// count and the last error are kept, because a deferral is not a failure.
    /// </summary>
    /// <param name="deferredAt">When the attempt was deferred.</param>
    /// <param name="nextAttemptAt">When the message becomes eligible again.</param>
    public void MarkConsumeDeferred(DateTimeOffset deferredAt, DateTimeOffset nextAttemptAt)
    {
        LastConsumeAttemptAt = deferredAt;
        NextConsumeAttemptAt = nextAttemptAt;
        ClaimedBy = null;
        ClaimedUntil = null;
    }
}
