using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace SharedKernel.EventSourcing.Npgsql.Tests.Integration;

/// <summary>Listens for the activities stopped under its own root activity and the measurements tagged with one schema, until disposed.</summary>
internal sealed class PostgreSqlTelemetryCapture : IDisposable
{
    private readonly ConcurrentQueue<Activity> stoppedActivities;
    private readonly ConcurrentQueue<string> measurements;
    private readonly Activity rootActivity;
    private readonly ActivityListener activityListener;
    private readonly MeterListener meterListener;

    private PostgreSqlTelemetryCapture(
        ConcurrentQueue<Activity> stoppedActivities,
        ConcurrentQueue<string> measurements,
        Activity rootActivity,
        ActivityListener activityListener,
        MeterListener meterListener)
    {
        this.stoppedActivities = stoppedActivities;
        this.measurements = measurements;
        this.rootActivity = rootActivity;
        this.activityListener = activityListener;
        this.meterListener = meterListener;
    }

    /// <summary>Gets the activities of the event sourcing source that stopped under the root activity.</summary>
    public IReadOnlyCollection<Activity> StoppedActivities => stoppedActivities;

    /// <summary>Gets the instrument name of each measurement tagged with the schema and the PostgreSQL database system.</summary>
    public IReadOnlyCollection<string> Measurements => measurements;

    /// <summary>Starts a root activity with the given name and listens for telemetry that the stores of the schema emit under it.</summary>
    /// <param name="rootName">The name of the root activity.</param>
    /// <param name="schema">The schema whose measurements are captured.</param>
    public static PostgreSqlTelemetryCapture Listening(string rootName, string schema)
    {
        var activities = new ConcurrentQueue<Activity>();
        var names = new ConcurrentQueue<string>();
        var root = new Activity(rootName);
        _ = root.Start();
        var activityListener = PostgreSqlEventStoreTestsHelpers.CreateActivityListener(activities, root);
        var meterListener = PostgreSqlEventStoreTestsHelpers.CreateMeterListener(names, schema);
        return new PostgreSqlTelemetryCapture(activities, names, root, activityListener, meterListener);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        meterListener.Dispose();
        activityListener.Dispose();
        rootActivity.Dispose();
    }
}
