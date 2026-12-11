using SharedKernel.Messaging;
using SharedKernel.Messaging.IntegrationEvents.CloudEvents;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Fixed values and rows shared by the payload reader and operator-control tests.</summary>
internal static class MessagingControlTestValues
{
    /// <summary>The consumer that owns the inspected transport rows.</summary>
    public const string Consumer = "control-consumer";

    /// <summary>A consumer that must never be affected by operations on <see cref="Consumer"/>.</summary>
    public const string OtherConsumer = "other-control-consumer";

    /// <summary>The recorded time of every seeded row.</summary>
    public static readonly DateTimeOffset RecordedAt = new(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);

    /// <summary>A republish or release time after <see cref="RecordedAt"/>.</summary>
    public static readonly DateTimeOffset ScheduledAt = RecordedAt.AddHours(1);

    /// <summary>Creates an unsaved outbox message with a chosen payload.</summary>
    /// <param name="payload">The stored payload text, or <see langword="null"/> for none.</param>
    /// <param name="enqueuedAt">The enqueue time.</param>
    /// <param name="workflowCorrelationId">The optional workflow identity.</param>
    /// <returns>The message.</returns>
    public static IntegrationEventOutboxMessage CreateOutbox(
        string? payload, DateTimeOffset enqueuedAt, Guid? workflowCorrelationId = null) => new(
        Guid.CreateVersion7(),
        new EventEnvelope(
            CloudEventConstants.Spec,
            CloudEventConstants.SpecVersion,
            Guid.CreateVersion7().ToString("D"),
            new Uri("urn:test:admin"),
            "admin.tour.created",
            1,
            enqueuedAt,
            "private-subject",
            "application/json",
            null,
            payload,
            EventPayloadEncoding.Json,
            null),
        enqueuedAt,
        workflowCorrelationId);
}
