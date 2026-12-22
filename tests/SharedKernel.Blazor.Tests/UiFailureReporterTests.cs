using System.Diagnostics;
using System.Reflection;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests privacy-safe reporting of handled UI failures.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class UiFailureReporterTests
{
    [Fact]
    public void Report_logs_only_type_operation_and_trace_ID_and_increments_the_counter()
    {
        // Arrange
        using var failures = ReportingScenario.NothingReported();
        using var activity = new Activity("test");
        activity.Start();
        var exception = new InvalidOperationException(HostileText.StackTrace);

        // Act
        failures.Reporter.Report(exception, "customers.import");

        // Assert
        var entry = failures.Logger.Records.ShouldHaveSingleItem();
        entry.EventId.Id.ShouldBe(UiFailureReporter.HandledFailureEventId);
        entry.EventId.Name.ShouldBe("HandledUiFailure");
        entry.Level.ShouldBe(LogLevel.Error);
        entry.Exception.ShouldBeNull();
        entry.Message.ShouldContain(typeof(InvalidOperationException).FullName!, StringComparison.Ordinal);
        entry.State.ShouldContain(new KeyValuePair<string, object?>("ErrorType", typeof(InvalidOperationException).FullName));
        entry.Message.ShouldContain("customers.import", StringComparison.Ordinal);
        entry.Message.ShouldContain(activity.TraceId.ToString(), StringComparison.Ordinal);
        entry.Message.ShouldNotContain("secret", StringComparison.Ordinal);
        entry.Message.ShouldNotContain("Orders.cs", StringComparison.Ordinal);
        entry.State.Any(pair => pair.Value?.ToString() is { } value && value.Contains("secret", StringComparison.Ordinal)).ShouldBeFalse();
        var measurement = failures.Meters.Measurements.ShouldHaveSingleItem();
        measurement.Instrument.ShouldBe(UiFailureReporter.HandledFailuresCounterName);
        measurement.Value.ShouldBe(1);
        measurement.Tags.Count.ShouldBe(2);
        measurement.Tags[UiFailureReporter.ErrorTypeTag].ShouldBe("System.InvalidOperationException");
        measurement.Tags[UiFailureReporter.OperationTag].ShouldBe("customers.import");
    }

    [Fact]
    public void Report_works_without_an_ambient_activity()
    {
        // Arrange
        using var failures = ReportingScenario.NothingReported();

        // Act
        failures.Reporter.Report(new TimeoutException("never logged"), "customers.import");

        // Assert
        var entry = failures.Logger.Records.ShouldHaveSingleItem();
        entry.Message.ShouldNotContain("never logged", StringComparison.Ordinal);
        entry.State.Where(pair => pair.Key == "TraceId").ShouldHaveSingleItem().Value.ShouldBeOfType<string>().ShouldBe(UiFailureReporter.UnknownTraceId);
    }

    [Theory]
    [InlineData(HostileText.Markup)]
    [InlineData(HostileText.MultilineStackTrace)]
    [InlineData("")]
    [InlineData("  ")]
    public void Unsafe_operation_names_are_replaced_by_a_constant(string operation)
    {
        // Arrange
        using var failures = ReportingScenario.NothingReported();

        // Act
        failures.Reporter.Report(new InvalidOperationException(), operation);

        // Assert
        failures.Logger.ShouldHaveLoggedOne("Operation", UiFailureReporter.UnknownOperation);
    }

    [Fact]
    public void Overlong_operation_names_are_replaced_by_a_constant()
    {
        // Arrange
        using var failures = ReportingScenario.NothingReported();

        // Act
        failures.Reporter.Report(new InvalidOperationException(), HostileText.VeryLong(10_000));

        // Assert
        failures.Logger.ShouldHaveLoggedOne("Operation", UiFailureReporter.UnknownOperation);
    }

    [Fact]
    public void Null_exception_is_rejected()
    {
        // Arrange
        using var failures = ReportingScenario.NothingReported();

        // Act
        var report = () => failures.Reporter.Report(null!, "operation");

        // Assert
        report.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void Unsafe_operation_is_counted_as_unknown()
    {
        // Arrange
        using var failures = ReportingScenario.NothingReported();

        // Act
        failures.Reporter.Report(new InvalidOperationException(), HostileText.Markup);

        // Assert
        failures.Meters.ShouldHaveCountedOne(UiFailureReporter.OperationTag, UiFailureReporter.UnknownOperation);
    }

    [Fact]
    public void Aggregate_exception_is_counted_by_its_first_inner_type()
    {
        // Arrange
        using var failures = ReportingScenario.NothingReported();

        // Act
        failures.Reporter.Report(new AggregateException(new TimeoutException(HostileText.StackTrace)), "op");

        // Assert
        failures.Meters.ShouldHaveCountedOne(UiFailureReporter.ErrorTypeTag, "System.TimeoutException");
    }

    [Fact]
    public void Target_invocation_exception_is_counted_by_its_inner_type()
    {
        // Arrange
        using var failures = ReportingScenario.NothingReported();

        // Act
        failures.Reporter.Report(new TargetInvocationException(new FormatException()), "op");

        // Assert
        failures.Meters.ShouldHaveCountedOne(UiFailureReporter.ErrorTypeTag, "System.FormatException");
    }

    [Fact]
    public void Constructor_rejects_null_arguments()
    {
        // Arrange
        using var meters = new MeterCollector(UiFailureReporter.MeterName);

        // Act
        var nullLogger = () => new UiFailureReporter(null!, meters);
        var nullFactory = () => new UiFailureReporter(new RecordingLogger<UiFailureReporter>(), null!);

        // Assert
        nullLogger.ShouldThrow<ArgumentNullException>();
        nullFactory.ShouldThrow<ArgumentNullException>();
    }
}
