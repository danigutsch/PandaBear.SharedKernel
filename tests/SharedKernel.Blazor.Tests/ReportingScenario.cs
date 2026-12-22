namespace SharedKernel.Blazor.Tests;

/// <summary>A failure reporter whose log records and measurements are collected.</summary>
internal sealed class ReportingScenario : IDisposable
{
    private ReportingScenario() => Reporter = new UiFailureReporter(Logger, Meters);

    /// <summary>Gets the logger of the reporter.</summary>
    public RecordingLogger<UiFailureReporter> Logger { get; } = new();

    /// <summary>Gets the meters of the reporter.</summary>
    public MeterCollector Meters { get; } = new(UiFailureReporter.MeterName);

    /// <summary>Gets the reporter under test.</summary>
    public UiFailureReporter Reporter { get; }

    /// <summary>Creates a reporter that has reported nothing.</summary>
    /// <returns>The scenario; the caller disposes it.</returns>
    public static ReportingScenario NothingReported() => new();

    /// <inheritdoc />
    public void Dispose() => Meters.Dispose();
}
