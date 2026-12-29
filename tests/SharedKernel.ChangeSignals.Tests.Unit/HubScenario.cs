using System.Runtime.CompilerServices;

namespace SharedKernel.ChangeSignals.Tests.Unit;

/// <summary>A hub with the channels <c>runs</c> and <c>jobs</c>, a recording logger and the topics the tests publish.</summary>
internal sealed class HubScenario : IAsyncDisposable
{
    /// <summary>A channel the hub is configured with.</summary>
    public const string Runs = "runs";

    /// <summary>A second channel the hub is configured with.</summary>
    public const string Jobs = "jobs";

    private HubScenario(int subscriberQueueCapacity, int signalHistoryCapacity = ChangeSignalHub.DefaultSignalHistoryCapacity)
        => Hub = new ChangeSignalHub([Runs, Jobs], Logger, subscriberQueueCapacity, signalHistoryCapacity);

    /// <summary>Gets the hub under test.</summary>
    public ChangeSignalHub Hub { get; }

    /// <summary>Gets the logger the hub writes to.</summary>
    public RecordingLogger<ChangeSignalHub> Logger { get; } = new();

    /// <summary>Gets every change on the <c>runs</c> channel.</summary>
    public static ChangeTopic AllRuns { get; } = new(Runs);

    /// <summary>Gets every change on the <c>jobs</c> channel.</summary>
    public static ChangeTopic AllJobs { get; } = new(Jobs);

    /// <summary>A hub with the default queue capacity.</summary>
    /// <returns>The scenario.</returns>
    public static HubScenario Started() => new(ChangeSignalHub.DefaultSubscriberQueueCapacity);

    /// <summary>A hub whose subscribers each queue at most <paramref name="capacity"/> signals.</summary>
    /// <param name="capacity">The queue capacity of each subscriber.</param>
    /// <returns>The scenario.</returns>
    public static HubScenario WithQueueCapacity(int capacity) => new(capacity);

    /// <summary>A hub that remembers the topics of at most <paramref name="capacity"/> signals.</summary>
    /// <param name="capacity">How many signals the hub remembers.</param>
    /// <returns>The scenario.</returns>
    public static HubScenario WithHistoryCapacity(int capacity) => new(ChangeSignalHub.DefaultSubscriberQueueCapacity, capacity);

    /// <summary>A change of one run.</summary>
    /// <param name="key">The key of the run.</param>
    /// <returns>The topic.</returns>
    public static ChangeTopic Run(string key) => new(Runs, key);

    /// <summary>Subscribes a new recorder to <paramref name="topics"/>.</summary>
    /// <param name="topics">The topics to subscribe to.</param>
    /// <returns>The recorder.</returns>
    public SignalRecorder Subscribe(params ChangeTopic[] topics)
    {
        var recorder = new SignalRecorder();
        _ = Hub.Subscribe(topics, recorder.Handle);
        return recorder;
    }

    /// <summary>Subscribes a new recorder to every run, unsubscribes it at once and keeps no reference to it.</summary>
    /// <returns>A weak reference to the recorder, which tells whether the hub still holds it.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public WeakReference SubscribedAndUnsubscribed()
    {
        var recorder = new SignalRecorder();
        Hub.Subscribe([AllRuns], recorder.Handle).Dispose();
        return new WeakReference(recorder);
    }

    /// <summary>Collects garbage until nothing holds the target of <paramref name="reference"/> any more, or until <paramref name="bound"/> has passed.</summary>
    /// <param name="reference">A weak reference to the object.</param>
    /// <param name="bound">How long the object may stay reachable.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <returns><see langword="true"/> when something still holds the object after <paramref name="bound"/>.</returns>
    public static async Task<bool> StaysReachable(WeakReference reference, TimeSpan bound, CancellationToken ct)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (!reference.IsAlive)
            {
                return false;
            }

            if (TimeProvider.System.GetElapsedTime(started) > bound)
            {
                return true;
            }

            // WHY: The thread that ended the delivery can still have it on its stack for a moment after its task completed, and it can be this thread.
            await Task.Delay(TimeSpan.FromMilliseconds(10), ct);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await Hub.DisposeAsync();

    /// <summary>Disposes the hub without waiting for its handlers.</summary>
    public void DisposeWithoutWaiting() => Hub.Dispose();
}
