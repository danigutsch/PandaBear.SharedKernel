using SharedKernel.EventSourcing;

namespace SharedKernel.Testing.EventSourcing;

/// <summary>One call that reached an <see cref="InMemoryEventStore" />, with the arguments the caller passed.</summary>
/// <param name="Kind">The store operation that was called.</param>
/// <param name="StreamId">The stream the call named, or <see langword="null" /> for <see cref="EventStoreOperation.LoadAfter" />.</param>
/// <param name="ExpectedRevision">The expected revision of an append, or <see langword="null" />.</param>
/// <param name="Events">The events of an append, or an empty list.</param>
/// <param name="CausationEventId">The causation event identifier of an append that passed one, or <see langword="null" />.</param>
/// <param name="AfterRevision">The revision a load started after, or <see langword="null" />.</param>
/// <param name="AfterPosition">The position a <see cref="EventStoreOperation.LoadAfter" /> started after, or <see langword="null" />.</param>
/// <param name="CancellationToken">The token the caller passed.</param>
public sealed record RecordedEventStoreCall(
    EventStoreOperation Kind,
    StreamId? StreamId,
    ExpectedStreamRevision? ExpectedRevision,
    IReadOnlyList<object> Events,
    Guid? CausationEventId,
    StreamRevision? AfterRevision,
    long? AfterPosition,
    CancellationToken CancellationToken);
