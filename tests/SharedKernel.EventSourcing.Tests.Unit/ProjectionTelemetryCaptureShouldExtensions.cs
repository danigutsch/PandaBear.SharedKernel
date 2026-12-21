using System.Diagnostics;

namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>States what a test expects a projection runner to have emitted, in the caller's words.</summary>
internal static class ProjectionTelemetryCaptureShouldExtensions
{
    /// <summary>Asserts that exactly one activity finished and that it carries the outcome.</summary>
    /// <param name="capture">The capture to inspect.</param>
    /// <param name="outcome">The expected outcome tag.</param>
    /// <returns>The activity, for further checks.</returns>
    public static Activity ShouldHaveSingleActivityWithOutcome(this ProjectionTelemetryCapture capture, string outcome)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var activity = capture.Activities.ShouldHaveSingleItem();
        activity.GetTagItem(ProjectionTelemetry.TagOutcome).ShouldBe(outcome);
        return activity;
    }

    /// <summary>Asserts that exactly one measurement was recorded and that it carries the outcome.</summary>
    /// <param name="capture">The capture to inspect.</param>
    /// <param name="outcome">The expected outcome tag.</param>
    /// <returns>The measurement, for further checks.</returns>
    public static (string Instrument, long Value, Dictionary<string, object?> Tags) ShouldHaveSingleMeasurementWithOutcome(
        this ProjectionTelemetryCapture capture, string outcome)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var measurement = capture.Measurements.ShouldHaveSingleItem();
        measurement.Tags[ProjectionTelemetry.TagOutcome].ShouldBe(outcome);
        return measurement;
    }
}
