using System.Collections.Concurrent;
using System.Diagnostics;

namespace SharedKernel.ObjectStorage.S3.Tests.Unit;

/// <summary>Collects the object-store spans of one test, although other tests use the same activity source.</summary>
internal sealed class OperationSpans : IDisposable
{
    private readonly ConcurrentQueue<Activity> stopped = new();
    private readonly Activity parent = new("test");
    private readonly ActivityListener listener;

    /// <summary>Starts collecting the spans started by the current asynchronous flow.</summary>
    public OperationSpans()
    {
        var source = S3ObjectStoreTelemetry.ActivitySource;
        listener = new ActivityListener
        {
            ShouldListenTo = candidate => ReferenceEquals(candidate, source),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Enqueue
        };
        ActivitySource.AddActivityListener(listener);
        parent.Start();
    }

    /// <summary>Gets the only span the test produced.</summary>
    public Activity Single => stopped.Where(activity => activity.TraceId == parent.TraceId).ShouldHaveSingleItem();

    /// <inheritdoc />
    public void Dispose()
    {
        parent.Dispose();
        listener.Dispose();
    }
}
