using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Instruments the telemetry of an <see cref="IdempotentIntegrationHandler{TIntegrationEvent}"/> on the activity source and meter that
/// the host owns.
/// </summary>
/// <remarks>
/// The handler emits the activity <see cref="ActivityHandle"/>, the counters <see cref="MetricIntegrationEvent"/> and
/// <see cref="MetricIdempotencyOperation"/>, and the tags <see cref="TagBoundedContext"/>, <see cref="TagIntegrationEventType"/>,
/// <see cref="TagIntegrationEventVersion"/>, <see cref="TagIdempotencyOutcome"/> and <see cref="TagOutcome"/>. The failure type uses the
/// standard <c>error.type</c> tag. The bounded context is a tag value, so several contexts of one process share the instruments.
/// </remarks>
public sealed class IntegrationEventHandlingTelemetry
{
    /// <summary>The outcome of an event that was handled.</summary>
    public const string OutcomeSuccess = "success";

    /// <summary>The outcome of an event that was skipped because an earlier delivery completed.</summary>
    public const string OutcomeSkipped = "skipped";

    /// <summary>The idempotency outcome of a delivery that took ownership of its event.</summary>
    public const string OutcomeAcquired = "acquired";

    /// <summary>The idempotency outcome of a delivery that completed its event.</summary>
    public const string OutcomeCompleted = "completed";

    /// <summary>The idempotency outcome of a duplicate whose observation could not be recorded.</summary>
    public const string OutcomeDuplicateObservationFailed = "duplicate_observation_failed";

    /// <summary>The outcome of an event that failed.</summary>
    public const string OutcomeError = "error";

    /// <summary>The name of the activity that wraps the handling of one event.</summary>
    public const string ActivityHandle = "sharedkernel.integration_events.handle";

    /// <summary>The name of the counter of handled, skipped and failed events.</summary>
    public const string MetricIntegrationEvent = "sharedkernel.integration_events.handled";

    /// <summary>The name of the counter of idempotency outcomes.</summary>
    public const string MetricIdempotencyOperation = "sharedkernel.integration_events.idempotency.operations";

    /// <summary>The tag key of the bounded context.</summary>
    public const string TagBoundedContext = "sharedkernel.integration_events.bounded_context";

    /// <summary>The tag key of the integration event type.</summary>
    public const string TagIntegrationEventType = "sharedkernel.integration_events.type";

    /// <summary>The tag key of the integration event version.</summary>
    public const string TagIntegrationEventVersion = "sharedkernel.integration_events.version";

    /// <summary>The tag key of the idempotency outcome.</summary>
    public const string TagIdempotencyOutcome = "sharedkernel.integration_events.idempotency.outcome";

    /// <summary>The tag key of the handling outcome.</summary>
    public const string TagOutcome = "sharedkernel.integration_events.outcome";

    private const string TagErrorType = "error.type";

    private readonly ActivitySource activitySource;
    private readonly string boundedContext;
    private readonly Counter<long> integrationEvents;
    private readonly Counter<long> idempotencyOperations;

    /// <summary>Initializes the telemetry of one bounded context.</summary>
    /// <param name="activitySource">The source that owns the handling activities.</param>
    /// <param name="meter">The meter that owns the counters.</param>
    /// <param name="boundedContext">The value of the bounded-context tag.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="activitySource"/> or <paramref name="meter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="boundedContext"/> is blank.</exception>
    public IntegrationEventHandlingTelemetry(ActivitySource activitySource, Meter meter, string boundedContext)
    {
        ArgumentNullException.ThrowIfNull(activitySource);
        ArgumentNullException.ThrowIfNull(meter);
        ArgumentException.ThrowIfNullOrWhiteSpace(boundedContext);

        this.activitySource = activitySource;
        this.boundedContext = boundedContext;
        integrationEvents = meter.CreateCounter<long>(
            MetricIntegrationEvent,
            unit: "{event}",
            description: "Number of integration events handled, skipped, or failed.");
        idempotencyOperations = meter.CreateCounter<long>(
            MetricIdempotencyOperation,
            unit: "{operation}",
            description: "Number of integration-event idempotency outcomes.");
    }

    /// <summary>Starts the activity that wraps the handling of one event.</summary>
    internal Activity? StartHandling(string eventType, int eventVersion)
    {
        var activity = activitySource.StartActivity(ActivityHandle, ActivityKind.Consumer);
        activity?.SetTag(TagBoundedContext, boundedContext);
        activity?.SetTag(TagIntegrationEventType, eventType);
        activity?.SetTag(TagIntegrationEventVersion, eventVersion);

        return activity;
    }

    /// <summary>Counts an idempotency outcome that carries no event tags.</summary>
    internal void CountIdempotency(string outcome) =>
        idempotencyOperations.Add(1, new KeyValuePair<string, object?>(TagOutcome, outcome));

    /// <summary>Records an event that an earlier delivery already completed.</summary>
    internal void RecordSkipped(Activity? activity, string eventType)
    {
        activity?.SetTag(TagOutcome, OutcomeSkipped);
        activity?.SetStatus(ActivityStatusCode.Ok);
        activity?.SetTag(TagIdempotencyOutcome, OutcomeSkipped);
        idempotencyOperations.Add(1, EventTags(eventType, OutcomeSkipped));
        integrationEvents.Add(1, EventTags(eventType, OutcomeSkipped));
    }

    /// <summary>Records that this delivery took ownership of its event.</summary>
    internal void RecordAcquired(Activity? activity, string eventType)
    {
        activity?.SetTag(TagIdempotencyOutcome, OutcomeAcquired);
        idempotencyOperations.Add(1, EventTags(eventType, OutcomeAcquired));
    }

    /// <summary>Records an event that was handled and completed.</summary>
    internal void RecordCompleted(Activity? activity, string eventType)
    {
        activity?.SetTag(TagOutcome, OutcomeSuccess);
        activity?.SetStatus(ActivityStatusCode.Ok);
        activity?.SetTag(TagIdempotencyOutcome, OutcomeCompleted);
        idempotencyOperations.Add(1, EventTags(eventType, OutcomeCompleted));
        integrationEvents.Add(1, EventTags(eventType, OutcomeSuccess));
    }

    /// <summary>Records an event whose handling failed.</summary>
    internal void RecordError(Activity? activity, string eventType, Exception exception)
    {
        activity?.SetTag(TagOutcome, OutcomeError);
        activity?.SetTag(TagErrorType, exception.GetType().Name);
        activity?.SetStatus(ActivityStatusCode.Error);
        idempotencyOperations.Add(1, EventTags(eventType, OutcomeError));
        integrationEvents.Add(1, EventTags(eventType, OutcomeError));
    }

    private static TagList EventTags(string eventType, string outcome)
    {
        return
        [
            new(TagIntegrationEventType, eventType),
            new(TagOutcome, outcome),
        ];
    }
}
