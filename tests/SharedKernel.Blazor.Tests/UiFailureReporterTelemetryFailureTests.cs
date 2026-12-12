namespace SharedKernel.Blazor.Tests;

/// <summary>Tests that a failing meter never breaks the reporting of a handled UI failure.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
[Collection(SerialConsoleError.Name)]
public sealed class UiFailureReporterTelemetryFailureTests
{
    [Fact]
    public void Throwing_meter_factory_cannot_break_reporting_and_the_log_is_still_written()
    {
        // Arrange
        var logger = new RecordingLogger<UiFailureReporter>();
        using var meters = new ThrowingMeterFactory();
        var reporter = new UiFailureReporter(logger, meters);

        // Act
        var failure = Record.Exception(() => reporter.Report(new InvalidOperationException(), "customers.import"));

        // Assert
        failure.ShouldBeNull();
        logger.Records.ShouldHaveSingleItem().EventId.Id.ShouldBe(UiFailureReporter.HandledFailureEventId);
    }

    [Fact]
    public void Throwing_listener_cannot_break_reporting_and_the_log_is_still_written()
    {
        // Arrange
        var logger = new RecordingLogger<UiFailureReporter>();
        using var meters = new MeterCollector(UiFailureReporter.MeterName) { ThrowOnMeasurement = true };
        var reporter = new UiFailureReporter(logger, meters);

        // Act
        var failure = Record.Exception(() => reporter.Report(new InvalidOperationException(), "customers.import"));

        // Assert
        failure.ShouldBeNull();
        logger.Records.ShouldHaveSingleItem().EventId.Id.ShouldBe(UiFailureReporter.HandledFailureEventId);
    }
}
