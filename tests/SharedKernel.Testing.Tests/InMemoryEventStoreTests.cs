using Microsoft.Extensions.Time.Testing;
using SharedKernel.EventSourcing;
using SharedKernel.Testing.EventSourcing;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the in-memory event store, its revision checks and its failure, cancellation and conflict hooks.</summary>
public sealed class InMemoryEventStoreTests
{
    private static readonly StreamId Stream = StreamId.From("tour-1");
    private static readonly StreamId OtherStream = StreamId.From("tour-2");

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Append_numbers_positions_globally_and_revisions_per_stream()
    {
        // Arrange
        var store = new InMemoryEventStore { TimeProvider = clock };

        // Act
        var first = await store.Append(Stream, ExpectedStreamRevision.NoStream, ["a", "b"], ct);
        var second = await store.Append(OtherStream, ExpectedStreamRevision.NoStream, ["c"], ct);
        var third = await store.Append(Stream, ExpectedStreamRevision.From(StreamRevision.From(2)), ["d"], ct);

        // Assert
        first.Select(e => (e.Position, e.Revision.Value)).ShouldBe([(1L, 1L), (2L, 2L)]);
        second.Select(e => (e.Position, e.Revision.Value)).ShouldBe([(3L, 1L)]);
        third.Select(e => (e.Position, e.Revision.Value)).ShouldBe([(4L, 3L)]);
        third.ShouldHaveSingleItem().RecordedAt.ShouldBe(clock.GetUtcNow());
        third.ShouldHaveSingleItem().EventType.ShouldBe("System.String");
        store.Envelopes.Select(e => e.Data).ShouldBe(["a", "b", "c", "d"]);
    }

    [Fact]
    public async Task Append_with_a_causation_event_stamps_every_envelope_and_rejects_an_empty_identifier()
    {
        // Arrange
        var store = new InMemoryEventStore();
        var causation = Guid.CreateVersion7();

        // Act
        var appended = await store.Append(Stream, ExpectedStreamRevision.Any, ["a", "b"], causation, ct);
        Func<Task> empty = async () => await store.Append(Stream, ExpectedStreamRevision.Any, ["c"], Guid.Empty, ct).AsTask();

        // Assert
        appended.ShouldAllSatisfy(envelope => envelope.CausationEventId.ShouldBe(causation));
        await empty.ShouldThrow<ArgumentException>();
        store.Envelopes.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 5)]
    public async Task Append_rejects_a_stale_expected_revision_and_stores_nothing(bool noStream, long expected)
    {
        // Arrange
        var store = new InMemoryEventStore();
        await store.Append(Stream, ExpectedStreamRevision.NoStream, ["a"], ct);
        var expectedRevision = noStream
            ? ExpectedStreamRevision.NoStream
            : ExpectedStreamRevision.From(StreamRevision.From(expected));
        Func<Task> stale = async () => await store.Append(Stream, expectedRevision, ["b"], ct).AsTask();

        // Act
        var thrown = await stale.ShouldThrow<ExpectedStreamRevisionConflictException>();

        // Assert
        thrown.ActualRevision.ShouldBe(StreamRevision.From(1));
        store.Envelopes.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Append_to_a_missing_stream_with_a_revision_reports_no_actual_revision()
    {
        // Arrange
        var store = new InMemoryEventStore();
        Func<Task> stale = async () => await store.Append(Stream, ExpectedStreamRevision.From(StreamRevision.From(1)), ["a"], ct).AsTask();

        // Act
        var thrown = await stale.ShouldThrow<ExpectedStreamRevisionConflictException>();

        // Assert
        thrown.ActualRevision.ShouldBeNull();
    }

    [Fact]
    public async Task Loads_page_by_revision_and_by_position()
    {
        // Arrange
        var store = new InMemoryEventStore();
        await store.Append(Stream, ExpectedStreamRevision.NoStream, ["a", "b", "c"], ct);
        await store.Append(OtherStream, ExpectedStreamRevision.NoStream, ["d"], ct);

        // Act
        var all = await store.Load(Stream, afterRevision: null, ct);
        var tail = await store.Load(Stream, StreamRevision.From(2), ct);
        var missing = await store.Load(StreamId.From("none"), afterRevision: null, ct);
        var page = await store.LoadAfter(1, 2, ct);

        // Assert
        all.Select(e => e.Data).ShouldBe(["a", "b", "c"]);
        tail.Select(e => e.Data).ShouldBe(["c"]);
        missing.ShouldBeEmpty();
        page.Select(e => e.Data).ShouldBe(["b", "c"]);
    }

    [Fact]
    public async Task Seed_stores_events_without_recording_calls_and_advances_the_position()
    {
        // Arrange
        var store = new InMemoryEventStore();
        var seeded = store.Seed(Stream, "a", "b");
        var envelope = new EventEnvelope(OtherStream, 10, StreamRevision.From(1), Guid.CreateVersion7(), "t", "x", clock.GetUtcNow());
        store.Seed(envelope);

        // Act
        var appended = await store.Append(OtherStream, ExpectedStreamRevision.From(StreamRevision.From(1)), ["y"], ct);
        Action gap = () => store.Seed(envelope with { Revision = StreamRevision.From(5) });

        // Assert
        seeded.Count.ShouldBe(2);
        appended.ShouldHaveSingleItem().Position.ShouldBe(11);
        store.Calls.ShouldHaveSingleItem();
        gap.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public async Task Calls_record_the_arguments_in_call_order()
    {
        // Arrange
        var store = new InMemoryEventStore();
        var causation = Guid.CreateVersion7();

        // Act
        await store.Append(Stream, ExpectedStreamRevision.NoStream, ["a"], causation, ct);
        await store.Load(Stream, StreamRevision.From(1), ct);
        await store.LoadAfter(7, 3, ct);

        // Assert
        store.Calls.ShouldBe(
        [
            new RecordedEventStoreCall(EventStoreOperation.Append, Stream, ExpectedStreamRevision.NoStream, store.Calls[0].Events, causation, null, null, ct),
            new RecordedEventStoreCall(EventStoreOperation.Load, Stream, null, store.Calls[1].Events, null, StreamRevision.From(1), null, ct),
            new RecordedEventStoreCall(EventStoreOperation.LoadAfter, null, null, store.Calls[2].Events, null, null, 7, ct),
        ]);
        store.Calls[0].Events.ShouldBe(["a"]);
        store.CallCount(EventStoreOperation.Load).ShouldBe(1);
    }

    [Fact]
    public async Task ConflictNext_rejects_the_next_append_once_even_with_a_matching_revision()
    {
        // Arrange
        var store = new InMemoryEventStore();
        store.ConflictNext();
        Func<Task> conflicting = async () => await store.Append(Stream, ExpectedStreamRevision.NoStream, ["a"], ct).AsTask();

        // Act
        await conflicting.ShouldThrow<ExpectedStreamRevisionConflictException>();
        await store.Append(Stream, ExpectedStreamRevision.NoStream, ["a"], ct);

        // Assert
        store.CallCount(EventStoreOperation.Append).ShouldBe(2);
        store.Envelopes.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Failure_hooks_throw_once_or_always_until_cleared()
    {
        // Arrange
        var store = new InMemoryEventStore();
        var once = new InvalidOperationException("append failed");
        store.FailNext(EventStoreOperation.Append, once);
        store.FailAlways(EventStoreOperation.Load, new IOException("read failed"));
        Func<Task> append = async () => await store.Append(Stream, ExpectedStreamRevision.Any, ["a"], ct).AsTask();
        Func<Task> load = async () => await store.Load(Stream, null, ct).AsTask();

        // Act
        var thrown = await append.ShouldThrow<InvalidOperationException>();
        await append();
        await load.ShouldThrow<IOException>();
        await load.ShouldThrow<IOException>();
        store.ClearFailures();
        var loaded = await store.Load(Stream, null, ct);

        // Assert
        thrown.ShouldBeSameAs(once);
        loaded.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_cancelled_token_and_the_cancel_hooks_throw_cancellation()
    {
        // Arrange
        var store = new InMemoryEventStore();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        store.CancelNext(EventStoreOperation.Append);
        store.CancelAlways(EventStoreOperation.LoadAfter);
        Func<Task> byToken = async () => await store.Load(Stream, null, cancelled.Token).AsTask();
        Func<Task> once = async () => await store.Append(Stream, ExpectedStreamRevision.Any, ["a"], ct).AsTask();
        Func<Task> always = async () => await store.LoadAfter(0, 1, ct).AsTask();

        // Act & Assert
        await byToken.ShouldThrow<OperationCanceledException>();
        await once.ShouldThrow<OperationCanceledException>();
        await store.Append(Stream, ExpectedStreamRevision.Any, ["a"], ct);
        await always.ShouldThrow<OperationCanceledException>();
        await always.ShouldThrow<OperationCanceledException>();
    }

    [Fact]
    public async Task AppendRule_rejects_an_append_before_it_is_stored_and_sees_every_stream()
    {
        // Arrange
        var seen = new List<int>();
        var store = new InMemoryEventStore
        {
            AppendRule = (stream, events, streams) =>
            {
                seen.Add(streams.Count);
                if (events.Contains("duplicate"))
                {
                    throw new InvalidOperationException("duplicate rejected");
                }
            },
        };
        await store.Append(Stream, ExpectedStreamRevision.NoStream, ["a"], ct);
        Func<Task> rejected = async () => await store.Append(OtherStream, ExpectedStreamRevision.NoStream, ["duplicate"], ct).AsTask();

        // Act
        await rejected.ShouldThrow<InvalidOperationException>();

        // Assert
        seen.ShouldBe([0, 1]);
        store.Envelopes.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task OnAppended_observes_the_stored_envelopes()
    {
        // Arrange
        var observed = new List<EventEnvelope>();
        var store = new InMemoryEventStore { OnAppended = envelopes => observed.AddRange(envelopes) };

        // Act
        await store.Append(Stream, ExpectedStreamRevision.Any, ["a", "b"], ct);

        // Assert
        observed.Select(e => e.Data).ShouldBe(["a", "b"]);
    }

    [Fact]
    public async Task Append_rejects_a_null_event_list_and_null_events()
    {
        // Arrange
        var store = new InMemoryEventStore();
        Func<Task> nullList = async () => await store.Append(Stream, ExpectedStreamRevision.Any, null!, ct).AsTask();
        Func<Task> nullEvent = async () => await store.Append(Stream, ExpectedStreamRevision.Any, [null!], ct).AsTask();
        Action undefinedOperation = () => store.CancelNext((EventStoreOperation)99);
        Action nullException = () => store.FailAlways(EventStoreOperation.Load, null!);

        // Act & Assert
        await nullList.ShouldThrow<ArgumentNullException>();
        await nullEvent.ShouldThrow<ArgumentNullException>();
        undefinedOperation.ShouldThrow<ArgumentOutOfRangeException>();
        nullException.ShouldThrow<ArgumentNullException>();
    }
}
