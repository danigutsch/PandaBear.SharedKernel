namespace SharedKernel.EventSourcing.Npgsql.Tests.Integration;

/// <summary>Verifies durable causation metadata on PostgreSQL event envelopes.</summary>
/// <param name="fixture">The shared PostgreSQL server fixture.</param>
public sealed class PostgreSqlEventCausationTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    [Fact]
    public async Task Append_persists_the_exact_cause_for_each_event_and_both_read_paths()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var options = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await using var store = new PostgreSqlEventStore(ConnectionString, new TestEventSerializer(), options);
        await PostgreSqlEventStoreTestsHelpers.CreateSchema(ConnectionString, options, ct);
        var stream = StreamId.From("affected-stream");
        var prior = await store.Append(stream, ExpectedStreamRevision.NoStream, [new TestEvent("accepted")], ct);
        var previousEvent = prior.ShouldHaveSingleItem();
        var triggeringEventId = Guid.NewGuid();
        var expectedRevision = ExpectedStreamRevision.From(previousEvent.Revision);

        // Act
        var appended = await store.Append(stream, expectedRevision,
            [new TestEvent("applied"), new TestEvent("recorded")], triggeringEventId, ct);
        var loaded = await store.Load(stream, previousEvent.Revision, ct);
        var projection = await store.LoadAfter(previousEvent.Position, maxCount: 10, ct);

        // Assert
        appended.Select(item => item.CausationEventId).ShouldBe([triggeringEventId, triggeringEventId]);
        loaded.ShouldBe(appended);
        projection.ShouldBe(appended);
        previousEvent.CausationEventId.ShouldBeNull();
    }

    [Fact]
    public async Task Unsuccessful_causal_appends_leave_the_stream_and_global_positions_unchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var options = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await using var store = new PostgreSqlEventStore(ConnectionString, new TestEventSerializer(), options);
        await PostgreSqlEventStoreTestsHelpers.CreateSchema(ConnectionString, options, ct);
        var stream = StreamId.From("unchanged-stream");
        var original = await store.Append(stream, ExpectedStreamRevision.NoStream, [new TestEvent("accepted")], ct);
        var committed = original.ShouldHaveSingleItem();
        var triggeringEventId = Guid.NewGuid();
        var events = new TestEvent[] { new("applied") };

        // Act
        var conflict = await ShouldAssertionExtensions.ShouldThrow<ExpectedStreamRevisionConflictException>((Func<Task>)(async () =>
            await store.Append(stream, ExpectedStreamRevision.NoStream, events, triggeringEventId, ct).AsTask()));
        var revision = ExpectedStreamRevision.From(committed.Revision);
        await ShouldAssertionExtensions.ShouldThrow<OperationCanceledException>((Func<Task>)(async () =>
            await store.Append(stream, revision, events, triggeringEventId, new CancellationToken(canceled: true)).AsTask()));
        var invalidCause = await ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<Task>)(async () =>
            await store.Append(stream, revision, events, Guid.Empty, ct).AsTask()));
        var loaded = await store.Load(stream, afterRevision: null, ct);
        var following = await store.LoadAfter(committed.Position, maxCount: 10, ct);

        // Assert
        conflict.ActualRevision.ShouldBe(committed.Revision);
        invalidCause.ParamName.ShouldBe("causationEventId");
        loaded.ShouldHaveSingleItem().ShouldBe(committed);
        following.ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancellation_during_second_event_rolls_back_the_causal_batch()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var appendCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var serializer = new CancelOnSecondEventSerializer(appendCancellation);
        var options = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await using var store = new PostgreSqlEventStore(ConnectionString, serializer, options);
        await PostgreSqlEventStoreTestsHelpers.CreateSchema(ConnectionString, options, ct);
        var stream = StreamId.From("cancelled-batch");
        var cause = Guid.NewGuid();

        // Act
        await ShouldAssertionExtensions.ShouldThrow<OperationCanceledException>((Func<Task>)(async () =>
            await store.Append(stream, ExpectedStreamRevision.NoStream,
                [new TestEvent("first"), new TestEvent("second")], cause, appendCancellation.Token).AsTask()));
        var visibleAfterCancellation = await store.Load(stream, afterRevision: null, ct);
        var globallyVisible = await store.LoadAfter(position: 0, maxCount: 10, ct);
        var retried = await store.Append(stream, ExpectedStreamRevision.NoStream, [new TestEvent("retry")], cause, ct);

        // Assert
        appendCancellation.IsCancellationRequested.ShouldBeTrue();
        visibleAfterCancellation.ShouldBeEmpty();
        globallyVisible.ShouldBeEmpty();
        var committed = retried.ShouldHaveSingleItem();
        committed.CausationEventId.ShouldBe(cause);
        committed.Revision.Value.ShouldBe(1);
    }
}
