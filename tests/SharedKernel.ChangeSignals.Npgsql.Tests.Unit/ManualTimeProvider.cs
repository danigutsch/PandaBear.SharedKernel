namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>A clock whose timers never elapse on their own: it records the delay of each and a test elapses the newest.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly Lock gate = new();
    private readonly List<TimeSpan> delays = [];
    private readonly Checkpoint started = new();
    private Action elapse = static () => { };

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (gate)
        {
            delays.Add(dueTime);
            elapse = () => callback(state);
        }

        started.Pass();
        return new InertTimer();
    }

    /// <summary>Waits until <paramref name="count"/> timers were started.</summary>
    /// <param name="count">The number of timers to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The delays of all timers started so far, in order.</returns>
    public async Task<IReadOnlyList<TimeSpan>> Started(int count, CancellationToken ct)
    {
        await started.Reached(count, ct);
        return Delays();
    }

    /// <summary>Returns the delays of all timers started so far, in order.</summary>
    /// <returns>The delays.</returns>
    public IReadOnlyList<TimeSpan> Delays()
    {
        lock (gate)
        {
            return [.. delays];
        }
    }

    /// <summary>Elapses the timer that was started last.</summary>
    public void Elapse()
    {
        Action newest;
        lock (gate)
        {
            newest = elapse;
        }

        newest();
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
