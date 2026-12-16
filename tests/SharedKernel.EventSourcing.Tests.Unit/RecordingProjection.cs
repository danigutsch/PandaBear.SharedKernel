namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>A projection that records the positions it applied and can fail on one of them.</summary>
/// <param name="name">The projection name.</param>
internal sealed class RecordingProjection(string name) : IProjection
{
    /// <summary>Gets the positions applied, in order.</summary>
    public List<long> Applied { get; } = [];

    /// <summary>Gets or sets the position at which <see cref="Apply"/> throws, or <see langword="null"/>.</summary>
    public long? FailAt { get; set; }

    /// <inheritdoc />
    public string Name => name;

    /// <inheritdoc />
    public ValueTask Apply(EventEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Position == FailAt)
        {
            throw new InvalidOperationException("The projection failed.");
        }

        Applied.Add(envelope.Position);

        return ValueTask.CompletedTask;
    }
}
