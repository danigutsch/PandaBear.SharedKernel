namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Owns the event store, checkpoints and telemetry capture that a projection runner test starts from.</summary>
internal sealed class ProjectionScenario : IDisposable
{
    private readonly List<IProjection> projections = [];

    private ProjectionScenario()
    {
    }

    /// <summary>Gets the telemetry the runner emits on.</summary>
    public ProjectionTelemetryCapture Capture { get; } = new();

    /// <summary>Gets the event store the runner reads.</summary>
    public ListEventStore Store { get; } = new();

    /// <summary>Gets the checkpoints the runner saves.</summary>
    public MemoryCheckpointStore Checkpoints { get; } = new();

    /// <summary>Starts with an empty event store, no saved checkpoints and no projections.</summary>
    public static ProjectionScenario Empty() => new();

    /// <summary>Adds a projection that records what it applied.</summary>
    /// <param name="name">The projection name.</param>
    public RecordingProjection AddProjection(string name)
    {
        var projection = new RecordingProjection(name);
        projections.Add(projection);
        return projection;
    }

    /// <summary>Creates a runner over the scenario's store, checkpoints, projections and telemetry.</summary>
    /// <param name="batchSize">The number of events that one read returns at most.</param>
    public ProjectionRunner Runner(int batchSize = 100) =>
        EventSourcingTestFactory.CreateRunner(Store, Checkpoints, projections, Capture, batchSize);

    /// <inheritdoc />
    public void Dispose() => Capture.Dispose();
}
