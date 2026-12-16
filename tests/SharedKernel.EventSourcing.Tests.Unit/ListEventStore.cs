namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>An event store that serves a fixed list of envelopes by global position and records every read.</summary>
internal sealed class ListEventStore : IEventStore
{
    private readonly List<EventEnvelope> envelopes = [];

    /// <summary>Gets the positions and batch sizes that callers read with, in order.</summary>
    public List<(long Position, int MaxCount)> Reads { get; } = [];

    /// <summary>Gets or sets an exception that every read throws, or <see langword="null"/>.</summary>
    public Exception? FailWith { get; set; }

    /// <summary>Adds an event at a global position.</summary>
    public void Add(long position, object data) => envelopes.Add(new EventEnvelope(
        StreamId.From("stream-1"),
        position,
        StreamRevision.From(position),
        Guid.NewGuid(),
        "test.event",
        data,
        DateTimeOffset.UnixEpoch));

    /// <inheritdoc />
    public ValueTask<IReadOnlyCollection<EventEnvelope>> LoadAfter(long position, int maxCount, CancellationToken ct)
    {
        Reads.Add((position, maxCount));
        if (FailWith is { } failure)
        {
            throw failure;
        }

        ct.ThrowIfCancellationRequested();
        IReadOnlyCollection<EventEnvelope> page = [.. envelopes.Where(envelope => envelope.Position > position).Take(maxCount).Reverse()];

        return ValueTask.FromResult(page);
    }

    /// <inheritdoc />
    public ValueTask<IReadOnlyCollection<EventEnvelope>> Append(
        StreamId streamId, ExpectedStreamRevision expectedRevision, IReadOnlyCollection<object> events, CancellationToken ct) =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public ValueTask<IReadOnlyCollection<EventEnvelope>> Append(
        StreamId streamId, ExpectedStreamRevision expectedRevision, IReadOnlyCollection<object> events, Guid causationEventId, CancellationToken ct) =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public ValueTask<IReadOnlyCollection<EventEnvelope>> Load(StreamId streamId, StreamRevision? afterRevision, CancellationToken ct) =>
        throw new NotSupportedException();
}
