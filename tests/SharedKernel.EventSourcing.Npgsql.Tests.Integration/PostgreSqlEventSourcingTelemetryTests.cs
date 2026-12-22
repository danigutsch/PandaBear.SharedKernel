namespace SharedKernel.EventSourcing.Npgsql.Tests.Integration;

/// <summary>Tests the activities and metrics emitted by the PostgreSQL event store and checkpoint store.</summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that supplies the per-test database.</param>
public sealed class PostgreSqlEventSourcingTelemetryTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    [Fact]
    public async Task Concurrent_telemetry_listeners_capture_only_their_trace_and_schema()
    {
        // Arrange
        var firstOptions = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        var secondOptions = PostgreSqlEventStoreTestsHelpers.CreateOptions();

        // Act
        var captures = await Task.WhenAll(
            PostgreSqlEventStoreTestsHelpers.CaptureTelemetry(
                ConnectionString,
                firstOptions,
                "first-telemetry-stream"),
            PostgreSqlEventStoreTestsHelpers.CaptureTelemetry(
                ConnectionString,
                secondOptions,
                "second-telemetry-stream"));

        // Assert
        captures[0].Activities.Length.ShouldBe(2);
        captures[1].Activities.Length.ShouldBe(2);
        captures[0].Measurements.Length.ShouldBe(4);
        captures[1].Measurements.Length.ShouldBe(4);
    }

    [Fact]
    public async Task Append_and_load_emit_telemetry()
    {
        // Arrange
        await using var scenario = await PostgreSqlEventSourcingScenario.Migrated(ConnectionString);
        using var telemetry = PostgreSqlTelemetryCapture.Listening("append-and-load-test", scenario.Options.Schema);
        var streamId = StreamId.From("catalog-tour-telemetry");

        // Act
        await scenario.Store.Append(
            streamId,
            ExpectedStreamRevision.NoStream,
            [new TestEvent("draft-created")],
            TestContext.Current.CancellationToken);
        _ = await scenario.Store.Load(streamId, afterRevision: null, TestContext.Current.CancellationToken);

        // Assert
        telemetry.ShouldHaveStoppedActivity(
            PostgreSqlEventSourcingTelemetry.ActivityAppend,
            (PostgreSqlEventSourcingTelemetry.TagOutcome, PostgreSqlEventSourcingTelemetry.OutcomeSuccess),
            ("db.system.name", "postgresql"),
            (PostgreSqlEventSourcingTelemetry.TagExpectedRevisionMode, PostgreSqlEventSourcingTelemetry.ExpectedRevisionNoStream));
        telemetry.ShouldHaveStoppedActivity(
            PostgreSqlEventSourcingTelemetry.ActivityLoad,
            ("db.system.name", "postgresql"),
            (PostgreSqlEventSourcingTelemetry.TagEventCount, 1));
        telemetry.ShouldHaveMeasured(
            PostgreSqlEventSourcingTelemetry.MetricAppendDuration,
            PostgreSqlEventSourcingTelemetry.MetricLoadDuration,
            PostgreSqlEventSourcingTelemetry.MetricEventsAppended,
            PostgreSqlEventSourcingTelemetry.MetricEventsLoaded);
    }

    [Fact]
    public async Task Append_conflict_emits_error_telemetry()
    {
        // Arrange
        await using var scenario = await PostgreSqlEventSourcingScenario.Migrated(ConnectionString);
        using var telemetry = PostgreSqlTelemetryCapture.Listening("append-conflict-test", scenario.Options.Schema);
        var streamId = StreamId.From("catalog-tour-telemetry-conflict");
        await scenario.Store.Append(
            streamId,
            ExpectedStreamRevision.NoStream,
            [new TestEvent("draft-created")],
            TestContext.Current.CancellationToken);

        // Act
        _ = await ShouldAssertionExtensions.ShouldThrow<ExpectedStreamRevisionConflictException>((Func<Task>)(async () => await scenario.Store.Append(
                streamId,
                ExpectedStreamRevision.NoStream,
                [new TestEvent("published")],
                TestContext.Current.CancellationToken).AsTask()));

        // Assert
        telemetry.ShouldHaveStoppedFailedActivity(
            PostgreSqlEventSourcingTelemetry.ActivityAppend,
            (PostgreSqlEventSourcingTelemetry.TagOutcome, PostgreSqlEventSourcingTelemetry.OutcomeConflict),
            (PostgreSqlEventSourcingTelemetry.TagActualRevision, 1L));
        telemetry.ShouldHaveMeasured(PostgreSqlEventSourcingTelemetry.MetricAppendConflicts);
    }

    [Fact]
    public async Task Checkpoint_store_emits_telemetry()
    {
        // Arrange
        await using var scenario = await PostgreSqlEventSourcingScenario.Migrated(ConnectionString);
        using var telemetry = PostgreSqlTelemetryCapture.Listening("checkpoint-test", scenario.Options.Schema);
        var checkpoint = new ProjectionCheckpoint("catalog-public-listing", 27);

        // Act
        await scenario.Checkpoints.Save(checkpoint, TestContext.Current.CancellationToken);
        _ = await scenario.Checkpoints.GetCheckpoint(checkpoint.ProjectionName, TestContext.Current.CancellationToken);

        // Assert
        telemetry.ShouldHaveStoppedActivity(
            PostgreSqlEventSourcingTelemetry.ActivityCheckpoint,
            (PostgreSqlEventSourcingTelemetry.TagOperation, "save_checkpoint"),
            ("db.system.name", "postgresql"),
            (PostgreSqlEventSourcingTelemetry.TagCheckpointPosition, 27L));
        telemetry.ShouldHaveStoppedActivity(
            PostgreSqlEventSourcingTelemetry.ActivityCheckpoint,
            (PostgreSqlEventSourcingTelemetry.TagOperation, "get_checkpoint"));
        telemetry.ShouldHaveMeasured(PostgreSqlEventSourcingTelemetry.MetricCheckpointDuration);
    }

    [Fact]
    public async Task Cancelled_operations_do_not_emit_error_telemetry()
    {
        // Arrange
        await using var scenario = await PostgreSqlEventSourcingScenario.Migrated(ConnectionString);
        using var telemetry = PostgreSqlTelemetryCapture.Listening("cancelled-operations-test", scenario.Options.Schema);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await scenario.Store.Append(
            StreamId.From("catalog-tour-cancelled-append"),
            ExpectedStreamRevision.NoStream,
            [new TestEvent("draft-created")],
            cancellation.Token)));
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await scenario.Store.Load(
            StreamId.From("catalog-tour-cancelled-load"),
            afterRevision: null,
            cancellation.Token)));
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await scenario.Store.LoadAfter(
            position: 0,
            maxCount: 1,
            cancellation.Token)));
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await scenario.Checkpoints.GetCheckpoint(
            "catalog-cancelled-projection",
            cancellation.Token)));
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await scenario.Checkpoints.Save(
            new ProjectionCheckpoint("catalog-cancelled-projection", 1),
            cancellation.Token)));

        // Assert
        telemetry.ShouldHaveStoppedNoFailure();
        telemetry.ShouldNotHaveMeasured(
            PostgreSqlEventSourcingTelemetry.MetricAppendDuration,
            PostgreSqlEventSourcingTelemetry.MetricLoadDuration,
            PostgreSqlEventSourcingTelemetry.MetricCheckpointDuration);
    }
}
