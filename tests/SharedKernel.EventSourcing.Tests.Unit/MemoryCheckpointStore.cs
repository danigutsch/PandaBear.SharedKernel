namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>A checkpoint store that keeps positions in memory.</summary>
internal sealed class MemoryCheckpointStore : IProjectionCheckpointStore
{
    private readonly Dictionary<string, long> positions = new(StringComparer.Ordinal);

    /// <summary>Sets the saved position of a projection.</summary>
    public void Set(string projectionName, long position) => positions[projectionName] = position;

    /// <summary>Gets the saved position of a projection, or <see langword="null"/> when none is saved.</summary>
    public long? PositionOf(string projectionName) => positions.TryGetValue(projectionName, out var position) ? position : null;

    /// <inheritdoc />
    public ValueTask<ProjectionCheckpoint?> GetCheckpoint(string projectionName, CancellationToken ct) =>
        ValueTask.FromResult(positions.TryGetValue(projectionName, out var position) ? new ProjectionCheckpoint(projectionName, position) : null);

    /// <inheritdoc />
    public ValueTask Save(ProjectionCheckpoint checkpoint, CancellationToken ct)
    {
        positions[checkpoint.ProjectionName] = checkpoint.Position;

        return ValueTask.CompletedTask;
    }
}
