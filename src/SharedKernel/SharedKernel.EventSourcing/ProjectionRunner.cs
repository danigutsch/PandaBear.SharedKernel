namespace SharedKernel.EventSourcing;

/// <summary>
/// Replays event-store events into projections and persists each projection's checkpoint.
/// </summary>
public sealed class ProjectionRunner
{
    private readonly IEventStore eventStore;
    private readonly IProjectionCheckpointStore checkpointStore;
    private readonly IProjection[] projections;
    private readonly ProjectionRunnerOptions options;

    /// <summary>Initializes a runner for the given projections.</summary>
    /// <param name="eventStore">The store that supplies events after a position.</param>
    /// <param name="checkpointStore">The store that keeps each projection's last processed position.</param>
    /// <param name="projections">The projections to run, in order.</param>
    /// <param name="options">The batch size and telemetry of the runner.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">Thrown when the service name of <paramref name="options" /> is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the batch size or poll interval of <paramref name="options" /> is not positive.</exception>
    public ProjectionRunner(
        IEventStore eventStore,
        IProjectionCheckpointStore checkpointStore,
        IEnumerable<IProjection> projections,
        ProjectionRunnerOptions options)
    {
        ArgumentNullException.ThrowIfNull(eventStore);
        ArgumentNullException.ThrowIfNull(checkpointStore);
        ArgumentNullException.ThrowIfNull(projections);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        this.eventStore = eventStore;
        this.checkpointStore = checkpointStore;
        this.projections = [.. projections];
        this.options = options;
    }

    /// <summary>
    /// Projects one batch of events for each configured projection.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of projected events.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct" /> is canceled.</exception>
    /// <remarks>
    /// A failure of a projection is recorded in telemetry and rethrown, so the polling host retries the batch from the
    /// last saved checkpoint. Cancellation is not recorded as a failure.
    /// </remarks>
    public async ValueTask<int> Project(CancellationToken ct)
    {
        var telemetry = options.Telemetry;
        var projectedEvents = 0;
        foreach (var projection in projections)
        {
            using var activity = telemetry.StartBatch(projection.Name);
            try
            {
                var checkpoint = await checkpointStore.GetCheckpoint(projection.Name, ct).ConfigureAwait(false);
                var position = checkpoint?.Position ?? 0;
                activity?.SetTag(ProjectionTelemetry.TagCheckpointPosition, position);

                var envelopes = await eventStore.LoadAfter(position, options.BatchSize, ct).ConfigureAwait(false);
                activity?.SetTag(ProjectionTelemetry.TagEventCount, envelopes.Count);
                if (envelopes.Count == 0)
                {
                    telemetry.RecordSkipped(activity, projection.Name);

                    continue;
                }

                var lastPosition = position;
                foreach (var envelope in envelopes.OrderBy(static envelope => envelope.Position))
                {
                    await projection.Apply(envelope, ct).ConfigureAwait(false);
                    lastPosition = envelope.Position;
                }

                await checkpointStore.Save(new ProjectionCheckpoint(projection.Name, lastPosition), ct).ConfigureAwait(false);
                projectedEvents += envelopes.Count;
                telemetry.RecordSuccess(activity, projection.Name, envelopes.Count, lastPosition);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                telemetry.RecordError(activity, projection.Name, exception);

                throw;
            }
        }

        return projectedEvents;
    }
}
