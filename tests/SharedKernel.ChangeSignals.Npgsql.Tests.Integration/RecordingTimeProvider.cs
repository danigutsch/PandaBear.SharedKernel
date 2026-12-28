namespace SharedKernel.ChangeSignals.Npgsql.Tests.Integration;

/// <summary>
/// A clock that records the delay of every timer and lets only the first few elapse, at once, so that a test reads the
/// delays of a retry loop without waiting for them and the loop then stays in its next delay.
/// </summary>
/// <param name="elapsing">The number of timers that elapse at once; later timers never elapse.</param>
internal sealed class RecordingTimeProvider(int elapsing) : TimeProvider
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(60);

    private readonly Lock gate = new();
    private readonly List<TimeSpan> delays = [];
    private readonly TaskCompletionSource parked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        bool elapses;
        lock (gate)
        {
            delays.Add(dueTime);
            elapses = delays.Count <= elapsing;
        }

        if (elapses)
        {
            _ = ThreadPool.QueueUserWorkItem(_ => callback(state));
        }
        else
        {
            _ = parked.TrySetResult();
        }

        return new InertTimer();
    }

    /// <summary>Waits until a timer was created that never elapses.</summary>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The delays of all timers created so far, in order.</returns>
    public async Task<IReadOnlyList<TimeSpan>> Parked(CancellationToken ct)
    {
        await parked.Task.WaitAsync(WaitBound, ct);
        lock (gate)
        {
            return [.. delays];
        }
    }

    private sealed class InertTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
