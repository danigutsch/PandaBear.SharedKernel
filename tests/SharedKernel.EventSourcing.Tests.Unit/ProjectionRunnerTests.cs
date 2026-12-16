using System.Diagnostics;

namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Tests the replay of event-store events into projections and the telemetry of the runner.</summary>
public sealed class ProjectionRunnerTests
{
    [Fact]
    public async Task Project_applies_events_in_position_order_and_saves_the_checkpoint()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var store = new ListEventStore();
        store.Add(11, new NameChanged("a"));
        store.Add(12, new NameChanged("b"));
        var checkpoints = new MemoryCheckpointStore();
        var projection = new RecordingProjection("tours");
        var runner = EventSourcingTestFactory.CreateRunner(store, checkpoints, [projection], capture);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var projected = await runner.Project(ct);

        // Assert
        projected.ShouldBe(2);
        projection.Applied.ShouldBe([11, 12], "the store returned the events in descending order");
        checkpoints.PositionOf("tours").ShouldBe(12);
    }

    [Fact]
    public async Task Project_resumes_after_the_saved_checkpoint_with_the_configured_batch_size()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var store = new ListEventStore();
        store.Add(1, new NameChanged("a"));
        store.Add(2, new NameChanged("b"));
        store.Add(3, new NameChanged("c"));
        var checkpoints = new MemoryCheckpointStore();
        checkpoints.Set("tours", 1);
        var projection = new RecordingProjection("tours");
        var runner = EventSourcingTestFactory.CreateRunner(store, checkpoints, [projection], capture, batchSize: 1);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var projected = await runner.Project(ct);

        // Assert
        projected.ShouldBe(1);
        store.Reads.ShouldBe([(1L, 1)]);
        projection.Applied.ShouldBe([2]);
        checkpoints.PositionOf("tours").ShouldBe(2);
    }

    [Fact]
    public async Task Project_keeps_a_separate_checkpoint_for_each_projection()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var store = new ListEventStore();
        store.Add(5, new NameChanged("a"));
        var checkpoints = new MemoryCheckpointStore();
        checkpoints.Set("done", 5);
        var done = new RecordingProjection("done");
        var behind = new RecordingProjection("behind");
        var runner = EventSourcingTestFactory.CreateRunner(store, checkpoints, [done, behind], capture);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var projected = await runner.Project(ct);

        // Assert
        projected.ShouldBe(1);
        done.Applied.ShouldBeEmpty();
        behind.Applied.ShouldBe([5]);
        checkpoints.PositionOf("behind").ShouldBe(5);
    }

    [Fact]
    public async Task Project_reports_a_skipped_batch_when_nothing_is_new()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var runner = EventSourcingTestFactory.CreateRunner(new ListEventStore(), new MemoryCheckpointStore(), [new RecordingProjection("tours")], capture);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var projected = await runner.Project(ct);

        // Assert
        projected.ShouldBe(0);
        var activity = capture.Activities.ShouldHaveSingleItem();
        activity.GetTagItem(ProjectionTelemetry.TagOutcome).ShouldBe("skipped");
        activity.Status.ShouldBe(ActivityStatusCode.Ok);
        var batch = capture.Measurements.ShouldHaveSingleItem();
        batch.Instrument.ShouldBe(ProjectionTelemetry.MetricProjectionBatch);
        batch.Tags[ProjectionTelemetry.TagProjectionName].ShouldBe("tours");
        batch.Tags[ProjectionTelemetry.TagOutcome].ShouldBe("skipped");
    }

    [Fact]
    public async Task Project_names_its_telemetry_with_the_shared_kernel_names()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var store = new ListEventStore();
        store.Add(7, new NameChanged("a"));
        var runner = EventSourcingTestFactory.CreateRunner(store, new MemoryCheckpointStore(), [new RecordingProjection("tours")], capture);
        var ct = TestContext.Current.CancellationToken;

        // Act
        _ = await runner.Project(ct);

        // Assert
        var activity = capture.Activities.ShouldHaveSingleItem();
        activity.OperationName.ShouldBe(ProjectionTelemetry.ActivityProjectionProcess);
        activity.GetTagItem(ProjectionTelemetry.TagBoundedContext).ShouldBe("ctx");
        activity.GetTagItem(ProjectionTelemetry.TagProjectionName).ShouldBe("tours");
        activity.GetTagItem(ProjectionTelemetry.TagEventCount).ShouldBe(1);
        activity.GetTagItem(ProjectionTelemetry.TagCheckpointPosition).ShouldBe(7L);
        activity.GetTagItem(ProjectionTelemetry.TagOutcome).ShouldBe("success");
        capture.Measurements.Select(m => (m.Instrument, m.Value)).ShouldBe(
            [(ProjectionTelemetry.MetricProjectionEvent, 1L), (ProjectionTelemetry.MetricProjectionBatch, 1L)]);
        ProjectionTelemetry.ActivityProjectionProcess.ShouldBe("sharedkernel.event_sourcing.projection.process");
        ProjectionTelemetry.MetricProjectionEvent.ShouldBe("sharedkernel.event_sourcing.projection.events");
        ProjectionTelemetry.MetricProjectionBatch.ShouldBe("sharedkernel.event_sourcing.projection.batches");
    }

    [Fact]
    public async Task Project_records_a_failing_projection_and_keeps_the_previous_checkpoint()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var store = new ListEventStore();
        store.Add(1, new NameChanged("a"));
        store.Add(2, new NameChanged("b"));
        var checkpoints = new MemoryCheckpointStore();
        var projection = new RecordingProjection("tours") { FailAt = 2 };
        var runner = EventSourcingTestFactory.CreateRunner(store, checkpoints, [projection], capture);
        var ct = TestContext.Current.CancellationToken;
        Func<Task> project = async () => await runner.Project(ct);

        // Act
        await project.ShouldThrow<InvalidOperationException>();

        // Assert
        checkpoints.PositionOf("tours").ShouldBeNull("the batch failed, so the next run replays it");
        var activity = capture.Activities.ShouldHaveSingleItem();
        activity.GetTagItem(ProjectionTelemetry.TagOutcome).ShouldBe("error");
        activity.GetTagItem("error.type").ShouldBe(nameof(InvalidOperationException));
        activity.Status.ShouldBe(ActivityStatusCode.Error);
        var batch = capture.Measurements.ShouldHaveSingleItem();
        batch.Tags[ProjectionTelemetry.TagOutcome].ShouldBe("error");
    }

    [Fact]
    public async Task Project_rethrows_cancellation_without_recording_a_failure()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var store = new ListEventStore();
        var runner = EventSourcingTestFactory.CreateRunner(store, new MemoryCheckpointStore(), [new RecordingProjection("tours")], capture);
        Func<Task> project = async () => await runner.Project(source.Token);

        // Act
        await project.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        capture.Measurements.ShouldBeEmpty("a canceled batch is not a failure");
    }

    [Fact]
    public async Task Project_records_an_operation_cancelled_exception_that_is_not_the_callers_cancellation()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var store = new ListEventStore { FailWith = new OperationCanceledException("a dependency timed out") };
        var runner = EventSourcingTestFactory.CreateRunner(store, new MemoryCheckpointStore(), [new RecordingProjection("tours")], capture);
        var ct = TestContext.Current.CancellationToken;
        Func<Task> project = async () => await runner.Project(ct);

        // Act
        await project.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        capture.Measurements.ShouldHaveSingleItem().Tags[ProjectionTelemetry.TagOutcome].ShouldBe("error");
    }

    [Fact]
    public void The_constructor_rejects_missing_dependencies_and_invalid_options()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var options = new ProjectionRunnerOptions(capture.Telemetry, "svc");
        var store = new ListEventStore();
        var checkpoints = new MemoryCheckpointStore();
        Func<object?> withoutStore = () => new ProjectionRunner(null!, checkpoints, [], options);
        Func<object?> withoutCheckpoints = () => new ProjectionRunner(store, null!, [], options);
        Func<object?> withoutProjections = () => new ProjectionRunner(store, checkpoints, null!, options);
        Func<object?> withoutOptions = () => new ProjectionRunner(store, checkpoints, [], null!);
        Func<object?> zeroBatch = () => new ProjectionRunner(store, checkpoints, [], options with { BatchSize = 0 });
        Func<object?> blankName = () => new ProjectionRunner(store, checkpoints, [], options with { ServiceName = " " });
        Func<object?> noInterval = () => new ProjectionRunner(store, checkpoints, [], options with { PollInterval = TimeSpan.Zero });

        // Act, Assert
        withoutStore.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("eventStore");
        withoutCheckpoints.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("checkpointStore");
        withoutProjections.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("projections");
        withoutOptions.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("options");
        zeroBatch.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("BatchSize");
        blankName.ShouldThrow<ArgumentException>().ParamName.ShouldBe("ServiceName");
        noInterval.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("PollInterval");
    }

    [Fact]
    public void ProjectionTelemetry_rejects_missing_sources_and_blank_names()
    {
        // Arrange
        using var source = new ActivitySource("test.telemetry.validation");
        using var meter = new System.Diagnostics.Metrics.Meter("test.telemetry.validation");
        Func<object?> withoutSource = () => new ProjectionTelemetry(null!, meter, "c");
        Func<object?> withoutMeter = () => new ProjectionTelemetry(source, null!, "c");
        Func<object?> blankContext = () => new ProjectionTelemetry(source, meter, "");

        // Act, Assert
        withoutSource.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("activitySource");
        withoutMeter.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("meter");
        blankContext.ShouldThrow<ArgumentException>().ParamName.ShouldBe("boundedContext");
    }
}
