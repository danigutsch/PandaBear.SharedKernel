using SharedKernel.EventSourcing;

namespace SharedKernel.Testing.EventSourcing;

/// <summary>
/// Thread-safe in-memory <see cref="IEventStore" /> with global positions, optimistic stream revision checks, call recording
/// and hooks that make a call fail, cancel or report a revision conflict. Every call honours a cancelled token before it does
/// anything else. The double stores the event objects as they are and does not serialize them.
/// </summary>
public sealed class InMemoryEventStore : IEventStore
{
    private readonly Lock gate = new();
    private readonly Dictionary<StreamId, List<EventEnvelope>> streams = [];
    private readonly List<RecordedEventStoreCall> calls = [];
    private readonly List<InjectedBehavior> behaviors = [];
    private long position;
    private bool conflictNext;

    /// <summary>Gets the clock that stamps appended events; the default is <see cref="TimeProvider.System" />.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets a rule that runs under the store's lock before an append is stored, after the revision check, with the stream, the events
    /// and a snapshot of every stream. It throws to reject the append, as a unique index of a durable store would. The default is none.
    /// </summary>
    public Action<StreamId, IReadOnlyCollection<object>, IReadOnlyDictionary<StreamId, IReadOnlyList<EventEnvelope>>>? AppendRule { get; init; }

    /// <summary>Gets an observer called after each stored append with the appended envelopes, outside the store's lock.</summary>
    public Action<IReadOnlyCollection<EventEnvelope>>? OnAppended { get; init; }

    /// <summary>Gets the calls received so far, in call order, including calls that were then failed, cancelled or rejected.</summary>
    public IReadOnlyList<RecordedEventStoreCall> Calls
    {
        get
        {
            lock (gate)
            {
                return [.. calls];
            }
        }
    }

    /// <summary>Gets every stored event in position order.</summary>
    public IReadOnlyList<EventEnvelope> Envelopes
    {
        get
        {
            lock (gate)
            {
                return [.. streams.Values.SelectMany(static stream => stream).OrderBy(static envelope => envelope.Position)];
            }
        }
    }

    /// <summary>Counts the recorded calls of one operation.</summary>
    /// <param name="operation">The store operation to count.</param>
    /// <returns>The number of calls, including failed, cancelled and rejected ones.</returns>
    public int CallCount(EventStoreOperation operation)
    {
        lock (gate)
        {
            return calls.Count(call => call.Kind == operation);
        }
    }

    /// <summary>Stores an envelope as it is, without a revision check or a recorded call, and advances the position past it.</summary>
    /// <param name="envelope">The envelope to store; its revision must follow the stream's last revision.</param>
    /// <exception cref="ArgumentNullException"><paramref name="envelope" /> is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">The envelope's revision does not follow the stream's last revision.</exception>
    public void Seed(EventEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        lock (gate)
        {
            var stream = GetOrCreateStream(envelope.StreamId);
            if (envelope.Revision.Value != stream.Count + 1L)
            {
                throw new InvalidOperationException("The revision of a seeded envelope must follow the last revision of its stream.");
            }

            stream.Add(envelope);
            position = Math.Max(position, envelope.Position);
        }
    }

    /// <summary>Stores events as an append would, without checks, rules or a recorded call.</summary>
    /// <param name="streamId">The stream to extend.</param>
    /// <param name="events">The events to store.</param>
    /// <returns>The stored envelopes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="events" /> or one of its items is <see langword="null" />.</exception>
    public IReadOnlyCollection<EventEnvelope> Seed(StreamId streamId, params IReadOnlyCollection<object> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        lock (gate)
        {
            return StoreEvents(streamId, events, causationEventId: null);
        }
    }

    /// <summary>Makes the next append, whatever its stream, throw <see cref="ExpectedStreamRevisionConflictException" />, once.</summary>
    public void ConflictNext()
    {
        lock (gate)
        {
            conflictNext = true;
        }
    }

    /// <summary>Makes the next call of an operation throw an exception, once.</summary>
    /// <param name="operation">The operation that fails.</param>
    /// <param name="exception">The exception to throw.</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation" /> is undefined.</exception>
    public void FailNext(EventStoreOperation operation, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        AddBehavior(operation, exception, once: true);
    }

    /// <summary>Makes every call of an operation throw an exception until <see cref="ClearFailures" />.</summary>
    /// <param name="operation">The operation that fails.</param>
    /// <param name="exception">The exception to throw; the same instance is thrown each time.</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation" /> is undefined.</exception>
    public void FailAlways(EventStoreOperation operation, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        AddBehavior(operation, exception, once: false);
    }

    /// <summary>
    /// Makes the next call of an operation throw <see cref="OperationCanceledException" /> although the caller's token is not
    /// cancelled, once, as a store whose own timeout or connection was cancelled would.
    /// </summary>
    /// <param name="operation">The operation that is cancelled.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation" /> is undefined.</exception>
    public void CancelNext(EventStoreOperation operation) => AddBehavior(operation, exception: null, once: true);

    /// <summary>Makes every call of an operation throw <see cref="OperationCanceledException" /> until <see cref="ClearFailures" />.</summary>
    /// <param name="operation">The operation that is cancelled.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation" /> is undefined.</exception>
    public void CancelAlways(EventStoreOperation operation) => AddBehavior(operation, exception: null, once: false);

    /// <summary>Removes every registered failure and cancellation. A pending <see cref="ConflictNext" /> stays.</summary>
    public void ClearFailures()
    {
        lock (gate)
        {
            behaviors.Clear();
        }
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyCollection<EventEnvelope>> Append(
        StreamId streamId,
        ExpectedStreamRevision expectedRevision,
        IReadOnlyCollection<object> events,
        CancellationToken ct) => await AppendEvents(streamId, expectedRevision, events, causationEventId: null, ct).ConfigureAwait(false);

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="causationEventId" /> is empty.</exception>
    public async ValueTask<IReadOnlyCollection<EventEnvelope>> Append(
        StreamId streamId,
        ExpectedStreamRevision expectedRevision,
        IReadOnlyCollection<object> events,
        Guid causationEventId,
        CancellationToken ct)
    {
        if (causationEventId == Guid.Empty)
        {
            throw new ArgumentException("The causation event identifier must be nonempty.", nameof(causationEventId));
        }

        return await AppendEvents(streamId, expectedRevision, events, causationEventId, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public ValueTask<IReadOnlyCollection<EventEnvelope>> Load(StreamId streamId, StreamRevision? afterRevision, CancellationToken ct)
    {
        Begin(new RecordedEventStoreCall(EventStoreOperation.Load, streamId, null, [], null, afterRevision, null, ct));
        lock (gate)
        {
            if (!streams.TryGetValue(streamId, out var stream))
            {
                return ValueTask.FromResult<IReadOnlyCollection<EventEnvelope>>([]);
            }

            return ValueTask.FromResult<IReadOnlyCollection<EventEnvelope>>(
                [.. stream.Where(envelope => afterRevision is null || envelope.Revision.Value > afterRevision.Value.Value)]);
        }
    }

    /// <inheritdoc />
    public ValueTask<IReadOnlyCollection<EventEnvelope>> LoadAfter(long position, int maxCount, CancellationToken ct)
    {
        Begin(new RecordedEventStoreCall(EventStoreOperation.LoadAfter, null, null, [], null, null, position, ct));
        lock (gate)
        {
            return ValueTask.FromResult<IReadOnlyCollection<EventEnvelope>>(
            [
                .. streams.Values
                    .SelectMany(static stream => stream)
                    .Where(envelope => envelope.Position > position)
                    .OrderBy(static envelope => envelope.Position)
                    .Take(maxCount),
            ]);
        }
    }

    private ValueTask<IReadOnlyCollection<EventEnvelope>> AppendEvents(
        StreamId streamId,
        ExpectedStreamRevision expectedRevision,
        IReadOnlyCollection<object> events,
        Guid? causationEventId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(events);
        Begin(new RecordedEventStoreCall(EventStoreOperation.Append, streamId, expectedRevision, [.. events], causationEventId, null, null, ct));
        IReadOnlyCollection<EventEnvelope> appended;
        lock (gate)
        {
            var currentRevision = streams.TryGetValue(streamId, out var stream) ? stream.Count : 0;
            if (conflictNext)
            {
                conflictNext = false;
                throw new ExpectedStreamRevisionConflictException(streamId, expectedRevision, Revision(currentRevision));
            }

            EnsureExpectedRevision(streamId, currentRevision, expectedRevision);
            AppendRule?.Invoke(
                streamId,
                events,
                streams.ToDictionary(static entry => entry.Key, static entry => (IReadOnlyList<EventEnvelope>)[.. entry.Value]));
            appended = StoreEvents(streamId, events, causationEventId);
        }

        OnAppended?.Invoke(appended);
        return ValueTask.FromResult(appended);
    }

    private List<EventEnvelope> StoreEvents(StreamId streamId, IReadOnlyCollection<object> events, Guid? causationEventId)
    {
        var stream = GetOrCreateStream(streamId);
        var appended = new List<EventEnvelope>(events.Count);
        foreach (var domainEvent in events)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            var envelope = new EventEnvelope(
                streamId,
                ++position,
                StreamRevision.From(stream.Count + 1L),
                Guid.CreateVersion7(),
                domainEvent.GetType().FullName ?? domainEvent.GetType().Name,
                domainEvent,
                TimeProvider.GetUtcNow())
            {
                CausationEventId = causationEventId,
            };
            stream.Add(envelope);
            appended.Add(envelope);
        }

        return appended;
    }

    private List<EventEnvelope> GetOrCreateStream(StreamId streamId)
    {
        if (!streams.TryGetValue(streamId, out var stream))
        {
            stream = [];
            streams.Add(streamId, stream);
        }

        return stream;
    }

    private static StreamRevision? Revision(int revision) => revision == 0 ? null : StreamRevision.From(revision);

    private static void EnsureExpectedRevision(StreamId streamId, int currentRevision, ExpectedStreamRevision expectedRevision)
    {
        if ((!expectedRevision.RequiresEmptyStream && expectedRevision.Value is null)
            || (expectedRevision.RequiresEmptyStream && currentRevision == 0)
            || expectedRevision.Value == currentRevision)
        {
            return;
        }

        throw new ExpectedStreamRevisionConflictException(streamId, expectedRevision, Revision(currentRevision));
    }

    private void Begin(RecordedEventStoreCall call)
    {
        InjectedBehavior? behavior = null;
        lock (gate)
        {
            calls.Add(call);
            var index = behaviors.FindIndex(candidate => candidate.Operation == call.Kind);
            if (index >= 0)
            {
                behavior = behaviors[index];
                if (behavior.Once)
                {
                    behaviors.RemoveAt(index);
                }
            }
        }

        call.CancellationToken.ThrowIfCancellationRequested();
        if (behavior is not null)
        {
            throw behavior.Exception ?? new OperationCanceledException("The store cancelled the call.");
        }
    }

    private void AddBehavior(EventStoreOperation operation, Exception? exception, bool once)
    {
        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "The operation is not defined.");
        }

        lock (gate)
        {
            behaviors.Add(new InjectedBehavior(operation, exception, once));
        }
    }

    private sealed record InjectedBehavior(EventStoreOperation Operation, Exception? Exception, bool Once);
}
