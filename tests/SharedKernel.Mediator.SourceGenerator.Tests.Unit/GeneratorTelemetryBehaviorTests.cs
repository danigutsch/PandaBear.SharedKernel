
namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Tests the activities and outcome tags that the generated mediator records for Send, Publish, notification handlers and streams.</summary>
public sealed class GeneratorTelemetryBehaviorTests
{

    [Fact]
    public async Task Completes_send_safely_when_no_listener_is_registered()
    {
        // Arrange
        using var ctx = GeneratedMediatorRuntimeContext.Create(GeneratorDispatchBehaviorTestSources.SendSuccess());
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.GetTourHandler"));
        var request = ctx.CreateInstance("Demo.GetTour", 5);

        // Act
        var response = await mediator.Send((IRequest<string>)request, CancellationToken.None);

        // Assert
        response.ShouldBe("tour:5");
    }

    [Fact]
    public async Task Records_error_outcome_and_error_type_tag_for_a_send_exception()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.SendWithException());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.GetTourHandler"));
        var request = ctx.CreateInstance("Demo.GetTour", 1);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<InvalidOperationException>((Func<Task>)(async () => await mediator.Send((IRequest<string>)request, CancellationToken.None).AsTask()));

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivitySend);
        span.ShouldHaveFailed("System.InvalidOperationException");
    }

    [Fact]
    public async Task Does_not_record_an_error_for_a_successful_send()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.SendSuccess());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.GetTourHandler"));
        var request = ctx.CreateInstance("Demo.GetTour", 7);

        // Act
        var response = await mediator.Send((IRequest<string>)request, CancellationToken.None);

        // Assert
        response.ShouldBe("tour:7");
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivitySend);
        span.ShouldHaveSucceeded();
    }

    [Fact]
    public async Task Does_not_record_an_error_when_a_send_handler_handles_the_exception_internally()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.SendWithHandledException());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.GetTourHandler"));
        var request = ctx.CreateInstance("Demo.GetTour", 1);

        // Act
        var response = await mediator.Send((IRequest<string>)request, CancellationToken.None);

        // Assert
        response.ShouldBe("fallback");
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivitySend);
        span.ShouldHaveSucceeded();
    }

    [Fact]
    public async Task Records_a_cancelled_outcome_for_send_cancellation()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.SendWithCancellation());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.GetTourHandler"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var request = ctx.CreateInstance("Demo.GetTour", 1);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await mediator.Send((IRequest<string>)request, cts.Token).AsTask()));

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivitySend);
        span.ShouldHaveBeenCancelled();
    }

    [Fact]
    public async Task Records_unsignaled_send_cancellation_as_an_error()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.SendWithUnexpectedCancellation());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.GetTourHandler"));
        var request = ctx.CreateInstance("Demo.GetTour", 1);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await mediator.Send((IRequest<string>)request, CancellationToken.None).AsTask()));

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivitySend);
        span.ShouldHaveFailed("System.OperationCanceledException");
    }

    [Fact]
    public async Task Records_a_cancelled_outcome_for_publish_cancellation()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.PublishWithCancellation());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.TourCreatedHandler"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var notification = ctx.CreateInstance("Demo.TourCreated", 1);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await mediator.Publish((INotification)notification, cts.Token).AsTask()));

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityPublish);
        span.ShouldHaveBeenCancelled();
    }

    [Fact]
    public async Task Records_unsignaled_publish_cancellation_as_an_error()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.PublishWithUnexpectedCancellation());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.TourCreatedHandler"));
        var notification = ctx.CreateInstance("Demo.TourCreated", 1);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await mediator.Publish((INotification)notification, CancellationToken.None).AsTask()));

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityPublish);
        span.ShouldHaveFailed("System.OperationCanceledException");
    }

    [Fact]
    public async Task Does_not_record_an_error_for_a_successful_publish()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.PublishSuccess());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.TourCreatedHandler"));
        var notification = ctx.CreateInstance("Demo.TourCreated", 1);

        // Act
        await mediator.Publish((INotification)notification, CancellationToken.None);

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityPublish);
        span.ShouldHaveSucceeded();
    }

    [Fact]
    public async Task Records_publish_error_type_without_exception_content()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.PublishWithException());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.TourCreatedHandler"));
        var notification = ctx.CreateInstance("Demo.TourCreated", 1);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<InvalidOperationException>((Func<Task>)(async () => await mediator.Publish((INotification)notification, CancellationToken.None).AsTask()));

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityPublish);
        span.ShouldHaveFailed("System.InvalidOperationException");
    }

    [Fact]
    public async Task Records_a_successful_notification_handler_span_for_sequential_publish()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.SequentialPublishSuccess());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(
            ctx.CreateInstance("Demo.TourCreatedHandlerOne"),
            ctx.CreateInstance("Demo.TourCreatedHandlerTwo"));
        var notification = ctx.CreateInstance("Demo.TourCreated", 1);

        // Act
        await mediator.Publish((INotification)notification, CancellationToken.None);

        // Assert
        var handlerSpans = scenario.Stopped.Where(a => a.OperationName == MediatorTelemetry.ActivityNotificationHandler).ToArray();
        handlerSpans.Length.ShouldBe(2);
        handlerSpans.ShouldAllSatisfy(static handlerSpan => handlerSpan.ShouldHaveSucceeded());
        handlerSpans.ShouldContain(static span => string.Equals(span.GetTagItem(MediatorTelemetry.TagHandlerName) as string, "TourCreatedHandlerOne", StringComparison.Ordinal));
        handlerSpans.ShouldContain(static span => string.Equals(span.GetTagItem(MediatorTelemetry.TagHandlerName) as string, "TourCreatedHandlerTwo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Records_a_cancelled_notification_handler_span_for_sequential_publish()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.SequentialPublishWithCancellation());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(
            ctx.CreateInstance("Demo.TourCreatedHandlerOne"),
            ctx.CreateInstance("Demo.TourCreatedHandlerTwo"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var notification = ctx.CreateInstance("Demo.TourCreated", 1);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () => await mediator.Publish((INotification)notification, cts.Token).AsTask()));

        // Assert
        var handlerSpan = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityNotificationHandler);
        var handlerName = handlerSpan.GetTagItem(MediatorTelemetry.TagHandlerName);
        handlerSpan.ShouldHaveBeenCancelled();
        handlerName.ShouldBe("TourCreatedHandlerOne");
    }

    [Fact]
    public async Task Records_a_failed_notification_handler_span_for_sequential_publish()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.SequentialPublishWithException());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(
            ctx.CreateInstance("Demo.TourCreatedHandlerOne"),
            ctx.CreateInstance("Demo.TourCreatedHandlerTwo"));
        var notification = ctx.CreateInstance("Demo.TourCreated", 1);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<InvalidOperationException>((Func<Task>)(async () => await mediator.Publish((INotification)notification, CancellationToken.None).AsTask()));

        // Assert
        var handlerSpan = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityNotificationHandler);
        var handlerName = handlerSpan.GetTagItem(MediatorTelemetry.TagHandlerName);
        handlerSpan.ShouldHaveFailed("System.InvalidOperationException");
        handlerName.ShouldBe("TourCreatedHandlerOne");
    }

    [Fact]
    public async Task Captures_stream_error_type_without_exception_content()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.StreamDispatchWithExceptionNoPipelines());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.StreamToursHandler"));
        var request = ctx.CreateInstance("Demo.StreamTours", 2);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<InvalidOperationException>((Func<Task>)(async () =>
        {
            await foreach (var _ in mediator.Send((IStreamRequest<string>)request, CancellationToken.None))
            {
                // WHY: Only draining the stream matters; it ends by throwing.
            }
        }));

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityStream);
        span.ShouldHaveFailed("System.InvalidOperationException");
    }

    [Fact]
    public async Task Records_a_cancelled_outcome_for_stream_cancellation_during_enumeration()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.StreamDispatchWithCancellationNoPipelines());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.StreamToursHandler"));
        using var cts = new CancellationTokenSource();
        var request = ctx.CreateInstance("Demo.StreamTours", 10);

        // Act
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () =>
        {
            await foreach (var _ in mediator.Send((IStreamRequest<string>)request, cts.Token))
            {
                await cts.CancelAsync();
            }
        }));

        // Assert
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityStream);
        span.ShouldHaveBeenCancelled();
    }

    [Fact]
    public async Task Closes_the_stream_span_after_enumeration_instead_of_after_send()
    {
        // Arrange
        using var scenario = MediatorTelemetryScenario.Create(GeneratorDispatchBehaviorTestSources.StreamDispatchNoPipelines());
        var ctx = scenario.Runtime;
        var mediator = ctx.CreateMediator(ctx.CreateInstance("Demo.StreamToursHandler"));
        var request = ctx.CreateInstance("Demo.StreamTours", 3);

        // Act
        var stream = mediator.Send((IStreamRequest<string>)request, CancellationToken.None);
        var stoppedBeforeEnumeration = scenario.Stopped.ToList();
        await foreach (var _ in stream)
        {
            // WHY: Enumerating the stream is what matters, not its items.
        }

        // Assert
        stoppedBeforeEnumeration.ShouldNotContain(a => a.OperationName == MediatorTelemetry.ActivityStream, "The span stays open until the stream is enumerated, because Send only returns the IAsyncEnumerable.");
        var span = scenario.Stopped.ShouldHaveSingleItem(a => a.OperationName == MediatorTelemetry.ActivityStream);
        span.ShouldHaveSucceeded();
    }

}
