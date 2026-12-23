using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using SharedKernel.Privacy;
using SharedKernel.Testing.Http;
using SharedKernel.Testing.Logging;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.AspNetCore.Conversions.Tests.Component;

/// <summary>Tests the queues and the dispatcher: a full queue, shutdown, failures of a custom target and target names.</summary>
public sealed class ConversionDispatcherTests
{
    private const string GaCookie = "_ga=GA1.1.123456789.1700000000";

    [Fact]
    public void A_full_queue_drops_the_event_and_counts_it_for_its_target()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(google, meters, options => options.QueueCapacity = 1, meta: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], GaCookie);
        var sender = host.Services.GetRequiredService<IConversionSender>();

        // Act
        sender.Send(visitor, ConversionHosts.Purchase("one"));
        sender.Send(visitor, ConversionHosts.Purchase("two"));

        // Assert
        Measurements.Dropped(meters).ShouldBe(["ga4/queue_full=1"]);
    }

    [Fact]
    public async Task Stop_sends_every_queued_event_before_it_returns_and_a_late_event_is_counted_as_shutdown()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(google, meters, meta: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], GaCookie);
        var dispatcher = host.Services.GetServices<IHostedService>().OfType<ConversionDispatcher>().ShouldHaveSingleItem();
        await dispatcher.StartAsync(TestContext.Current.CancellationToken);
        var sender = host.Services.GetRequiredService<IConversionSender>();
        sender.Send(visitor, ConversionHosts.Purchase("one"));
        sender.Send(visitor, ConversionHosts.Purchase("two"));

        // Act
        await dispatcher.StopAsync(TestContext.Current.CancellationToken);
        sender.Send(visitor, ConversionHosts.Purchase("late"));

        // Assert
        google.Requests.Sum(request => System.Text.Json.JsonElement.Parse(request.Body!).GetProperty("events").GetArrayLength()).ShouldBe(2);
        Measurements.Dropped(meters).ShouldBe(["ga4/shutdown=1"]);
    }

    [Fact]
    public async Task Stop_gives_up_after_the_shutdown_timeout_and_counts_what_it_left()
    {
        // Arrange
        using var google = new GatedHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var logs = new RecordingLoggerProvider();
        var time = new FakeTimeProvider();
        using var host = ConversionHosts.Build(google, meters, options => options.ShutdownTimeout = TimeSpan.FromSeconds(2), logs, time, meta: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], GaCookie);
        var sender = host.Services.GetRequiredService<IConversionSender>();
        sender.Send(visitor, ConversionHosts.Purchase("one"));
        var dispatcher = host.Services.GetServices<IHostedService>().OfType<ConversionDispatcher>().ShouldHaveSingleItem();
        await dispatcher.StartAsync(TestContext.Current.CancellationToken);
        await google.WaitForRequests(1, TestContext.Current.CancellationToken);
        sender.Send(visitor, ConversionHosts.Purchase("two"));

        // Act
        var stop = dispatcher.StopAsync(TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(2));
        await stop;

        // Assert
        Measurements.Dropped(meters).ShouldBe(["ga4/shutdown=2"]);
        var warning = logs.Records.ShouldHaveSingleItem(record => record.EventId.Id == ConversionTelemetry.UnsentAtShutdownEventId);
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldStartWith("2 conversion events", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_event_older_than_72_hours_is_dropped_for_every_target_as_expired()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(handler, meters);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics, ConsentCategory.Marketing], GaCookie);
        var old = new ConversionEvent("purchase", "old", new Uri("https://shop.test/done"), TimeProvider.System.GetUtcNow().AddHours(-73));

        // Act
        await ConversionHosts.Deliver(host, visitor, old);

        // Assert
        handler.Requests.ShouldBeEmpty();
        Measurements.Dropped(meters).ShouldBeEquivalentTo("ga4/expired=1", "meta/expired=1");
    }

    [Fact]
    public async Task A_custom_target_receives_events_and_a_failing_one_is_counted_by_its_exception()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var logs = new RecordingLoggerProvider();
        var working = new StubConversionTarget("working");
        var rejecting = new StubConversionTarget("rejecting", new HttpRequestException("secret-message", null, System.Net.HttpStatusCode.BadGateway));
        var failing = new StubConversionTarget("failing", new InvalidOperationException("secret-message"));
        using var host = ConversionHosts.Build(handler, meters, logs: logs, ga4: false, meta: false, addTargets: builder => builder.AddTarget(_ => working).AddTarget(_ => rejecting).AddTarget(_ => failing));
        var visitor = ConversionHosts.Visitor(host, []);

        // Act
        await ConversionHosts.Deliver(host, visitor, ConversionHosts.Purchase());

        // Assert
        working.Received.ShouldHaveSingleItem().Event.EventId.ShouldBe("order-1");
        Measurements.Dropped(meters).ShouldBeEquivalentTo("rejecting/rejected=1", "failing/send_failed=1");
        logs.Records.ShouldAllSatisfy(record => record.Message.ShouldNotContain("secret-message", StringComparison.Ordinal));
        logs.Records.ShouldContain(record => record.EventId.Id == ConversionTelemetry.SendRejectedEventId && record.Message.Contains("502", StringComparison.Ordinal));
        logs.Records.ShouldContain(record => record.EventId.Id == ConversionTelemetry.SendFailedEventId && record.Message.Contains("InvalidOperationException", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_target_added_by_type_is_resolved_from_the_services()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(handler, meters, ga4: false, meta: false, addTargets: builder => builder.AddTarget<ServiceConversionTarget>());

        // Act
        await ConversionHosts.Deliver(host, ConversionHosts.Visitor(host, []), ConversionHosts.Purchase());

        // Assert
        host.Services.GetRequiredService<ServiceConversionTarget>().Received.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Two_targets_with_the_same_name_or_a_blank_name_stop_the_host_at_start()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var duplicates = ConversionHosts.Build(handler, meters, ga4: false, meta: false, addTargets: builder => builder.AddTarget(_ => new StubConversionTarget("same")).AddTarget(_ => new StubConversionTarget("same")));
        using var blank = ConversionHosts.Build(handler, meters, ga4: false, meta: false, addTargets: builder => builder.AddTarget(_ => new StubConversionTarget(" ")));

        // Act
        var startDuplicates = async () => await ConversionHosts.Deliver(duplicates, ConversionHosts.Visitor(duplicates, []), ConversionHosts.Purchase());
        var startBlank = async () => await ConversionHosts.Deliver(blank, ConversionHosts.Visitor(blank, []), ConversionHosts.Purchase());
        var duplicate = await startDuplicates.ShouldThrow<InvalidOperationException>();
        var unnamed = await startBlank.ShouldThrow<InvalidOperationException>();

        // Assert
        duplicate.Message.ShouldContain("same", StringComparison.Ordinal);
        unnamed.Message.ShouldContain("blank name", StringComparison.Ordinal);
    }

    [Fact]
    public void A_failing_meter_listener_does_not_break_dropping()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName) { ThrowOnMeasurement = true };
        using var host = ConversionHosts.Build(google, meters, meta: false);
        var visitor = ConversionHosts.Visitor(host, []);

        // Act
        host.Services.GetRequiredService<IConversionSender>().Send(visitor, ConversionHosts.Purchase());

        // Assert
        meters.Measurements.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_setting_no_target_and_no_background_service_exist_and_sending_does_nothing()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(handler, meters, ga4: false, meta: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics, ConsentCategory.Marketing], GaCookie);

        // Act
        host.Services.GetRequiredService<IConversionSender>().Send(visitor, ConversionHosts.Purchase());
        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);

        // Assert
        host.Services.GetServices<IHostedService>().OfType<ConversionDispatcher>().ShouldBeEmpty();
        handler.Requests.ShouldBeEmpty();
        meters.Measurements.ShouldBeEmpty();
    }

    [Fact]
    public void The_sender_refuses_null_arguments_and_the_options_are_validated()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(handler, meters, ga4: false, meta: false);
        var sender = host.Services.GetRequiredService<IConversionSender>();
        var validator = new ConversionOptionsValidator();

        // Act, Assert
        Action noContext = () => sender.Send(null!, ConversionHosts.Purchase());
        Action noEvent = () => sender.Send(ConversionHosts.Visitor(host, []), null!);
        noContext.ShouldThrow<ArgumentNullException>();
        noEvent.ShouldThrow<ArgumentNullException>();
        validator.Validate(null, new ConversionOptions { QueueCapacity = 0 }).Failed.ShouldBeTrue();
        validator.Validate(null, new ConversionOptions { ShutdownTimeout = TimeSpan.Zero }).Failed.ShouldBeTrue();
        validator.Validate(null, new ConversionOptions()).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void The_telemetry_names_and_event_IDs_follow_the_standard()
    {
        // Act, Assert
        ConversionTelemetry.MeterName.ShouldBe("SharedKernel.AspNetCore.Conversions");
        ConversionTelemetry.DroppedEventsCounterName.ShouldBe("sharedkernel.conversions.events.dropped");
        ConversionTelemetry.TargetTag.ShouldBe("sharedkernel.conversions.target");
        ConversionTelemetry.ReasonTag.ShouldBe("sharedkernel.conversions.reason");
        ConversionTelemetry.SendRejectedEventId.ShouldBe(4801);
        ConversionTelemetry.SendFailedEventId.ShouldBe(4802);
        ConversionTelemetry.UnsentAtShutdownEventId.ShouldBe(4803);
    }
}
