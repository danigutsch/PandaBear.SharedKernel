using System.Diagnostics;

namespace SharedKernel.EventSourcing.Npgsql.Tests.Integration;

/// <summary>Assertions on the telemetry that a <see cref="PostgreSqlTelemetryCapture"/> recorded.</summary>
internal static class PostgreSqlTelemetryCaptureShouldExtensions
{
    /// <summary>Asserts that an activity with the operation name and every given tag stopped.</summary>
    public static void ShouldHaveStoppedActivity(
        this PostgreSqlTelemetryCapture capture,
        string operation,
        params (string Key, object Value)[] tags) =>
        capture.StoppedActivities.ShouldContain(activity => Matches(activity, operation, tags));

    /// <summary>Asserts that an activity with the operation name, the error status and every given tag stopped.</summary>
    public static void ShouldHaveStoppedFailedActivity(
        this PostgreSqlTelemetryCapture capture,
        string operation,
        params (string Key, object Value)[] tags) =>
        capture.StoppedActivities.ShouldContain(activity =>
            Matches(activity, operation, tags) && activity.Status == ActivityStatusCode.Error);

    /// <summary>Asserts that no activity stopped with the error status or the error outcome.</summary>
    public static void ShouldHaveStoppedNoFailure(this PostgreSqlTelemetryCapture capture) =>
        capture.StoppedActivities.ShouldNotContain(activity =>
            activity.Status == ActivityStatusCode.Error
            || PostgreSqlEventStoreTestsHelpers.HasTag(activity, PostgreSqlEventSourcingTelemetry.TagOutcome, PostgreSqlEventSourcingTelemetry.OutcomeError));

    /// <summary>Asserts that each named instrument recorded a measurement.</summary>
    public static void ShouldHaveMeasured(this PostgreSqlTelemetryCapture capture, params string[] instruments)
    {
        foreach (var instrument in instruments)
        {
            capture.Measurements.ShouldContain(instrument, StringComparer.Ordinal);
        }
    }

    /// <summary>Asserts that none of the named instruments recorded a measurement.</summary>
    public static void ShouldNotHaveMeasured(this PostgreSqlTelemetryCapture capture, params string[] instruments)
    {
        foreach (var instrument in instruments)
        {
            capture.Measurements.ShouldNotContain(instrument, StringComparer.Ordinal);
        }
    }

    private static bool Matches(Activity activity, string operation, (string Key, object Value)[] tags) =>
        string.Equals(activity.OperationName, operation, StringComparison.Ordinal)
        && tags.All(tag => PostgreSqlEventStoreTestsHelpers.HasTag(activity, tag.Key, tag.Value));
}
