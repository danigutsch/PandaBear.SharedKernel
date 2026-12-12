using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>Tests the fallback counter and the outage and process-local log events of the shared fixed-window policies.</summary>
public sealed class SharedFixedWindowTelemetryTests
{
    [Theory]
    [InlineData("Development", LogLevel.Information)]
    [InlineData("Production", LogLevel.Warning)]
    public void A_policy_without_a_shared_store_reports_its_process_local_allowance_once(string environmentName, LogLevel expectedLevel)
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe(environmentName);

        // Act
        probe.Telemetry.ProcessLocal("visitors");
        probe.Telemetry.ProcessLocal("visitors");
        probe.Telemetry.ProcessLocal("login");

        // Assert
        var records = probe.Logger.Records;
        records.Count.ShouldBe(2, "each policy is reported once");
        records.ShouldAllSatisfy(record =>
        {
            record.Level.ShouldBe(expectedLevel);
            record.EventId.Id.ShouldBe(RateLimitingTelemetry.SharedStoreNotConfiguredEventId);
        });
        records[0].Message.ShouldContain("visitors", StringComparison.Ordinal);
        records[1].Message.ShouldContain("login", StringComparison.Ordinal);
        probe.Meters.Measurements.ShouldBeEmpty("a process-local policy is no fallback");
    }

    [Fact]
    public void A_fallback_is_counted_with_the_policy_tag_only()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();
        var failure = new SharedFixedWindowStoreUnavailableException("The store at 10.0.0.5:6379 did not answer.", new TimeoutException("10.0.0.5:6379"));

        // Act
        probe.Telemetry.Unavailable("visitors", failure);

        // Assert
        var measurement = probe.Meters.Measurements.ShouldHaveSingleItem();
        measurement.Instrument.ShouldBe(RateLimitingTelemetry.SharedStoreFallbacksCounterName);
        measurement.Value.ShouldBe(1);
        measurement.Tags.Keys.ShouldBe([RateLimitingTelemetry.PolicyTag], "no client or store address is a tag");
        measurement.Tags[RateLimitingTelemetry.PolicyTag].ShouldBe("visitors");
        var record = probe.Logger.Records.ShouldHaveSingleItem();
        record.Message.ShouldNotContain("10.0.0.5", "the outage log carries the failure type, never its message");
        record.State.Select(static pair => pair.Key).Order(StringComparer.Ordinal).ToArray().ShouldBe(["ErrorType", "Policy", "{OriginalFormat}"], "the entry carries the policy and the failure type only");
    }

    [Fact]
    public void A_store_failure_without_an_inner_exception_is_logged_with_its_own_type()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();

        // Act
        probe.Telemetry.Unavailable("visitors", new SharedFixedWindowStoreUnavailableException());

        // Assert
        var record = probe.Logger.Records.ShouldHaveSingleItem();
        record.Message.ShouldContain(typeof(SharedFixedWindowStoreUnavailableException).FullName!, StringComparison.Ordinal);
    }

    [Fact]
    public void An_answer_without_an_outage_logs_nothing()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();

        // Act
        probe.Telemetry.Answered("visitors");

        // Assert
        probe.Logger.Records.ShouldBeEmpty("only the end of an outage is reported");
    }

    [Fact]
    public void An_outage_that_ends_and_starts_again_is_logged_each_time()
    {
        // Arrange
        using var probe = new SharedFixedWindowProbe();
        var failure = new SharedFixedWindowStoreUnavailableException();

        // Act
        probe.Telemetry.Unavailable("visitors", failure);
        probe.Telemetry.Unavailable("login", failure);
        probe.Telemetry.Answered("visitors");
        probe.Telemetry.Answered("login");
        probe.Telemetry.Unavailable("visitors", failure);

        // Assert
        probe.Logger.Records.Select(static record => record.EventId.Id).ShouldBe(
        [
            RateLimitingTelemetry.SharedStoreUnavailableEventId,
            RateLimitingTelemetry.SharedStoreRestoredEventId,
            RateLimitingTelemetry.SharedStoreUnavailableEventId,
        ]);
        probe.FallbackPolicies.ShouldBe(["visitors", "login", "visitors"]);
    }

    /// <summary>The faults to simulate: a throwing logger, meter factory or metric listener.</summary>
    public static TheoryData<string> Faults => ["logger", "factory", "listener"];

    [Theory]
    [MemberData(nameof(Faults))]
    public void A_failing_logger_meter_factory_or_listener_never_breaks_a_decision(string fault)
    {
        // Arrange
        using var meters = new MeterCollector(RateLimitingTelemetry.MeterName) { ThrowOnMeasurement = fault == "listener" };
        using var throwingFactory = new ThrowingMeterFactory();
        IMeterFactory meterFactory = fault == "factory" ? throwingFactory : meters;
        ILogger<SharedFixedWindowTelemetry> logger = fault == "logger" ? new ThrowingLogger<SharedFixedWindowTelemetry>() : new RecordingLogger<SharedFixedWindowTelemetry>();
        var telemetry = new SharedFixedWindowTelemetry(meterFactory, logger, new HostingEnvironment { EnvironmentName = "Production" });

        // Act
        telemetry.ProcessLocal("visitors");
        telemetry.Unavailable("visitors", new SharedFixedWindowStoreUnavailableException());
        telemetry.Answered("visitors");
        var completed = true;

        // Assert
        completed.ShouldBeTrue("a telemetry failure is surfaced on standard error and never reaches the rate limiter");
    }
}
