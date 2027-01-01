using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Idempotency;
using SharedKernel.Idempotency.EntityFrameworkCore;
using SharedKernel.Messaging.IntegrationEvents;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests that the inbox decorator runs a handler once per event and records skipped duplicates.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.IdempotencyCapability)]
public sealed class IdempotentIntegrationHandlerTests
{
    private const string ScopePrefix = "orders.integration-event.";
    private static readonly Guid EventId = Guid.Parse("7d3f0f4a-7a3c-4d0e-bb43-4a7e6a1d2c11");

    [Fact]
    public async Task Handle_runs_the_handler_once_and_skips_and_records_the_redelivery()
    {
        // Arrange
        await using var scenario = IdempotentHandlerScenario.ForUndeliveredEvent(EventId);
        var ct = TestContext.Current.CancellationToken;

        // Act
        await scenario.Handler.Handle(scenario.Event, ct);
        scenario.Time.Advance(TimeSpan.FromMinutes(1));
        await scenario.Handler.Handle(scenario.Event, ct);

        // Assert
        scenario.Inner.Handled.ShouldBe(1);
        var duplicate = scenario.Recorder.Recorded.ShouldHaveSingleItem();
        duplicate.Scope.ShouldBe(IdempotencyScope.From("orders.integration-event.test.created.v1"));
        duplicate.EventId.ShouldBe(EventId);
        duplicate.ObservedAt.ShouldBe(scenario.Time.GetUtcNow());
        var stored = await scenario.Store.Get(new IdempotencyOperation(duplicate.Scope, IdempotencyKey.From(EventId.ToString("N"))), ct);
        var entry = stored.ShouldNotBeNull();
        entry.State.ShouldBe(IdempotencyEntryState.Completed);
        entry.ResultFingerprint.ShouldBe(EventId.ToString("N"));
        scenario.Telemetry.Outcomes(IntegrationEventHandlingTelemetry.MetricIntegrationEvent).ShouldBe(["success", "skipped"]);
        scenario.Telemetry.Activities.Select(a => a.GetTagItem(IntegrationEventHandlingTelemetry.TagIdempotencyOutcome)).ShouldBe(["completed", "skipped"]);
        scenario.Telemetry.Activities.Select(a => a.GetTagItem(IntegrationEventHandlingTelemetry.TagBoundedContext)).ShouldBe(["ctx", "ctx"]);
        scenario.Telemetry.Activities.Select(a => a.GetTagItem(IntegrationEventHandlingTelemetry.TagIntegrationEventType)).ShouldBe(["test.created", "test.created"]);
        scenario.Telemetry.Activities.Select(a => a.GetTagItem(IntegrationEventHandlingTelemetry.TagIntegrationEventVersion)).ShouldBe([1, 1]);
    }

    [Fact]
    public async Task Handle_leaves_a_failed_delivery_open_so_the_next_delivery_runs_again()
    {
        // Arrange
        await using var scenario = IdempotentHandlerScenario.ForUndeliveredEvent(EventId);
        scenario.Inner.FailWith = new InvalidOperationException("boom");
        var ct = TestContext.Current.CancellationToken;

        // Act
        await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await scenario.Handler.Handle(scenario.Event, ct));
        scenario.Inner.FailWith = null;
        await scenario.Handler.Handle(scenario.Event, ct);

        // Assert
        scenario.Inner.Handled.ShouldBe(1);
        scenario.Recorder.Recorded.ShouldBeEmpty("the failed first delivery never completed, so the second one is not a duplicate");
        scenario.Telemetry.Outcomes(IntegrationEventHandlingTelemetry.MetricIntegrationEvent).ShouldBe(["error", "success"]);
        scenario.Telemetry.Activities[0].GetTagItem("error.type").ShouldBe(nameof(InvalidOperationException));
    }

    [Fact]
    public async Task Handle_counts_a_duplicate_whose_observation_could_not_be_recorded_and_still_skips_it()
    {
        // Arrange
        await using var scenario = IdempotentHandlerScenario.ForUndeliveredEvent(EventId);
        var ct = TestContext.Current.CancellationToken;
        await scenario.Handler.Handle(scenario.Event, ct);
        scenario.Recorder.FailWith = new TimeoutException("database busy");

        // Act
        await scenario.Handler.Handle(scenario.Event, ct);

        // Assert
        scenario.Inner.Handled.ShouldBe(1);
        scenario.Telemetry.Outcomes(IntegrationEventHandlingTelemetry.MetricIdempotencyOperation).ShouldContain("duplicate_observation_failed");
        scenario.Telemetry.Outcomes(IntegrationEventHandlingTelemetry.MetricIntegrationEvent).ShouldBe(["success", "skipped"]);
    }

    [Fact]
    public async Task Handle_takes_over_an_entry_that_an_earlier_attempt_started_but_never_completed()
    {
        // Arrange
        await using var scenario = IdempotentHandlerScenario.ForUndeliveredEvent(EventId);
        var ct = TestContext.Current.CancellationToken;
        var operation = new IdempotencyOperation(
            IdempotencyScope.From("orders.integration-event.test.created.v1"), IdempotencyKey.From(EventId.ToString("N")));
        _ = await scenario.Store.TryStart(operation, scenario.Time.GetUtcNow(), TimeSpan.Zero, ct);

        // Act
        await scenario.Handler.Handle(scenario.Event, ct);

        // Assert
        scenario.Inner.Handled.ShouldBe(1);
        scenario.Telemetry.Outcomes(IntegrationEventHandlingTelemetry.MetricIntegrationEvent).ShouldBe(["success"]);
    }

    [Fact]
    public async Task Handle_fails_when_a_concurrent_delivery_holds_an_unfinished_entry()
    {
        // Arrange
        using var telemetry = new HandlingTelemetryCapture();
        var inner = new CountingIntegrationEventHandler();
        var handler = new IdempotentIntegrationHandler<ConsumerTestIntegrationEvent>(
            inner,
            new StartedEntryIdempotencyStore(),
            TimeProvider.System,
            new RecordingDuplicateRecorder(),
            new IdempotentIntegrationEventOptions(IdempotentIntegrationHandlerTestFactory.ScopePrefix, telemetry.Telemetry));
        var integrationEvent = new ConsumerTestIntegrationEvent(EventId, DateTimeOffset.UnixEpoch, Guid.NewGuid(), "c", "n");
        var ct = TestContext.Current.CancellationToken;

        // Act
        var failure = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await handler.Handle(integrationEvent, ct));

        // Assert
        failure.Message.ShouldContain(EventId.ToString(), StringComparison.Ordinal);
        inner.Handled.ShouldBe(0);
        telemetry.Outcomes(IntegrationEventHandlingTelemetry.MetricIntegrationEvent).ShouldBe(["error"]);
    }

    [Fact]
    public async Task AddIdempotentIntegrationHandler_registers_the_decorator_around_the_handler()
    {
        // Arrange
        using var telemetry = new HandlingTelemetryCapture();
        var inner = new CountingIntegrationEventHandler();
        var services = new ServiceCollection();
        services.AddSingleton<IIdempotencyStore>(_ => new EfIdempotencyStore<ConsumerIdempotencyDbContext>(ConsumerIdempotencyTestServices.Create()));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IIntegrationEventDuplicateRecorder>(new RecordingDuplicateRecorder());
        services.AddSingleton(inner);

        // Act
        services.AddIdempotentIntegrationHandler<ConsumerTestIntegrationEvent, CountingIntegrationEventHandler>(
            new IdempotentIntegrationEventOptions(ScopePrefix, telemetry.Telemetry));
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var resolved = scope.ServiceProvider.GetRequiredService<IIntegrationEventHandler<ConsumerTestIntegrationEvent>>();

        // Assert
        resolved.ShouldBeOfType<IdempotentIntegrationHandler<ConsumerTestIntegrationEvent>>();
    }

    [Fact]
    public void The_constructor_and_registration_reject_missing_arguments()
    {
        // Arrange
        using var telemetry = new HandlingTelemetryCapture();
        var options = new IdempotentIntegrationEventOptions(ScopePrefix, telemetry.Telemetry);
        var inner = new CountingIntegrationEventHandler();
        using var dbContext = ConsumerIdempotencyTestServices.Create();
        var store = new EfIdempotencyStore<ConsumerIdempotencyDbContext>(dbContext);
        var recorder = new RecordingDuplicateRecorder();
        var services = new ServiceCollection();
        Func<object?> withoutInner = () => new IdempotentIntegrationHandler<ConsumerTestIntegrationEvent>(null!, store, TimeProvider.System, recorder, options);
        Func<object?> withoutStore = () => new IdempotentIntegrationHandler<ConsumerTestIntegrationEvent>(inner, null!, TimeProvider.System, recorder, options);
        Func<object?> withoutClock = () => new IdempotentIntegrationHandler<ConsumerTestIntegrationEvent>(inner, store, null!, recorder, options);
        Func<object?> withoutRecorder = () => new IdempotentIntegrationHandler<ConsumerTestIntegrationEvent>(inner, store, TimeProvider.System, null!, options);
        Func<object?> withoutOptions = () => new IdempotentIntegrationHandler<ConsumerTestIntegrationEvent>(inner, store, TimeProvider.System, recorder, null!);
        Func<object?> withoutServices = () => IdempotentIntegrationHandlerServiceCollectionExtensions
            .AddIdempotentIntegrationHandler<ConsumerTestIntegrationEvent, CountingIntegrationEventHandler>(null!, options);
        Func<object?> withoutRegistrationOptions = () => services.AddIdempotentIntegrationHandler<ConsumerTestIntegrationEvent, CountingIntegrationEventHandler>(null!);

        // Act, Assert
        withoutInner.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("inner");
        withoutStore.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("idempotencyStore");
        withoutClock.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("timeProvider");
        withoutRecorder.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("duplicateRecorder");
        withoutOptions.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("options");
        withoutServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
        withoutRegistrationOptions.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("options");
    }

    [Fact]
    public void The_telemetry_rejects_missing_sources_and_blank_names()
    {
        // Arrange
        using var source = new ActivitySource("test.handling.validation");
        using var meter = new Meter("test.handling.validation");
        Func<object?> withoutSource = () => new IntegrationEventHandlingTelemetry(null!, meter, "c");
        Func<object?> withoutMeter = () => new IntegrationEventHandlingTelemetry(source, null!, "c");
        Func<object?> blankContext = () => new IntegrationEventHandlingTelemetry(source, meter, "");

        // Act, Assert
        withoutSource.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("activitySource");
        withoutMeter.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("meter");
        blankContext.ShouldThrow<ArgumentException>().ParamName.ShouldBe("boundedContext");
    }
}
