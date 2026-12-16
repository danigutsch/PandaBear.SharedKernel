using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace SharedKernel.EventSourcing;

/// <summary>
/// Instruments the telemetry of a <see cref="ProjectionRunner" /> on the activity source and meter that the host owns.
/// </summary>
/// <remarks>
/// The runner emits the activity <see cref="ActivityProjectionProcess" />, the counters <see cref="MetricProjectionEvent" /> and
/// <see cref="MetricProjectionBatch" />, and the tags <see cref="TagBoundedContext" />, <see cref="TagProjectionName" />,
/// <see cref="TagCheckpointPosition" />, <see cref="TagEventCount" /> and <see cref="TagOutcome" />. The failure type uses the standard
/// <c>error.type</c> tag. The bounded context is a tag value, so several contexts of one process share the instruments.
/// </remarks>
public sealed class ProjectionTelemetry
{
    /// <summary>Gets the outcome of a batch that projected events.</summary>
    public const string OutcomeSuccess = "success";

    /// <summary>Gets the outcome of a batch that found no new events.</summary>
    public const string OutcomeSkipped = "skipped";

    /// <summary>Gets the outcome of a batch that failed.</summary>
    public const string OutcomeError = "error";

    /// <summary>The name of the activity that wraps one projection batch.</summary>
    public const string ActivityProjectionProcess = "sharedkernel.event_sourcing.projection.process";

    /// <summary>The name of the counter of processed events.</summary>
    public const string MetricProjectionEvent = "sharedkernel.event_sourcing.projection.events";

    /// <summary>The name of the counter of processed batches.</summary>
    public const string MetricProjectionBatch = "sharedkernel.event_sourcing.projection.batches";

    /// <summary>The tag key of the bounded context.</summary>
    public const string TagBoundedContext = "sharedkernel.event_sourcing.bounded_context";

    /// <summary>The tag key of the projection name.</summary>
    public const string TagProjectionName = "sharedkernel.event_sourcing.projection.name";

    /// <summary>The tag key of the checkpoint position.</summary>
    public const string TagCheckpointPosition = "sharedkernel.event_sourcing.checkpoint.position";

    /// <summary>The tag key of the number of events in a batch.</summary>
    public const string TagEventCount = "sharedkernel.event_sourcing.event.count";

    /// <summary>The tag key of the batch outcome.</summary>
    public const string TagOutcome = "sharedkernel.event_sourcing.outcome";

    private const string TagErrorType = "error.type";

    private readonly ActivitySource activitySource;
    private readonly string boundedContext;
    private readonly Counter<long> events;
    private readonly Counter<long> batches;

    /// <summary>Initializes the telemetry of one bounded context.</summary>
    /// <param name="activitySource">The source that owns the projection activities.</param>
    /// <param name="meter">The meter that owns the projection counters.</param>
    /// <param name="boundedContext">The value of the bounded-context tag.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="activitySource" /> or <paramref name="meter" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="boundedContext" /> is blank.</exception>
    public ProjectionTelemetry(ActivitySource activitySource, Meter meter, string boundedContext)
    {
        ArgumentNullException.ThrowIfNull(activitySource);
        ArgumentNullException.ThrowIfNull(meter);
        ArgumentException.ThrowIfNullOrWhiteSpace(boundedContext);

        this.activitySource = activitySource;
        this.boundedContext = boundedContext;
        events = meter.CreateCounter<long>(
            MetricProjectionEvent,
            unit: "{event}",
            description: "Number of events processed by projections.");
        batches = meter.CreateCounter<long>(
            MetricProjectionBatch,
            unit: "{batch}",
            description: "Number of projection batches processed.");
    }

    /// <summary>Starts the activity of one projection batch.</summary>
    internal Activity? StartBatch(string projectionName)
    {
        var activity = activitySource.StartActivity(ActivityProjectionProcess, ActivityKind.Internal);
        activity?.SetTag(TagBoundedContext, boundedContext);
        activity?.SetTag(TagProjectionName, projectionName);

        return activity;
    }

    /// <summary>Records a batch that found no new events.</summary>
    internal void RecordSkipped(Activity? activity, string projectionName)
    {
        activity?.SetTag(TagOutcome, OutcomeSkipped);
        activity?.SetStatus(ActivityStatusCode.Ok);
        batches.Add(1, Tags(projectionName, OutcomeSkipped));
    }

    /// <summary>Records a batch that projected events.</summary>
    internal void RecordSuccess(Activity? activity, string projectionName, int eventCount, long position)
    {
        activity?.SetTag(TagCheckpointPosition, position);
        activity?.SetTag(TagOutcome, OutcomeSuccess);
        activity?.SetStatus(ActivityStatusCode.Ok);
        events.Add(eventCount, Tags(projectionName, OutcomeSuccess));
        batches.Add(1, Tags(projectionName, OutcomeSuccess));
    }

    /// <summary>Records a batch that failed.</summary>
    internal void RecordError(Activity? activity, string projectionName, Exception exception)
    {
        activity?.SetTag(TagOutcome, OutcomeError);
        activity?.SetTag(TagErrorType, exception.GetType().Name);
        activity?.SetStatus(ActivityStatusCode.Error);
        batches.Add(1, Tags(projectionName, OutcomeError));
    }

    private static TagList Tags(string projectionName, string outcome)
    {
        return
        [
            new(TagProjectionName, projectionName),
            new(TagOutcome, outcome),
        ];
    }
}
