namespace SharedKernel.ChangeSignals.Tests.Unit;

/// <summary>A subscriber that keeps what it receives and lets a test wait for a number of signals without sleeping.</summary>
internal sealed class SignalRecorder
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(30);

    private readonly Lock gate = new();
    private readonly List<ChangeSignal> received = [];
    private readonly List<(int Count, TaskCompletionSource Reached)> waiters = [];
    private int cancellations;

    /// <summary>Gets a snapshot of the received signals in delivery order.</summary>
    public IReadOnlyList<ChangeSignal> Signals
    {
        get
        {
            lock (gate)
            {
                return [.. received];
            }
        }
    }

    /// <summary>Gets how many times <see cref="Then"/> ended because the token of the subscription was cancelled.</summary>
    public int Cancellations => Volatile.Read(ref cancellations);

    /// <summary>Gets or sets what the handler does with a signal after recording it.</summary>
    public Func<ChangeSignal, CancellationToken, ValueTask> Then { get; set; } = static (_, _) => ValueTask.CompletedTask;

    /// <summary>The handler to subscribe with.</summary>
    /// <param name="signal">The delivered signal.</param>
    /// <param name="ct">The token of the subscription.</param>
    /// <returns>A task that ends when <see cref="Then"/> ended.</returns>
    public async ValueTask Handle(ChangeSignal signal, CancellationToken ct)
    {
        lock (gate)
        {
            received.Add(signal);
            foreach (var (count, reached) in waiters)
            {
                if (received.Count >= count)
                {
                    reached.TrySetResult();
                }
            }
        }

        try
        {
            await Then(signal, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _ = Interlocked.Increment(ref cancellations);
            throw;
        }
    }

    /// <summary>Waits until at least <paramref name="count"/> signals were received.</summary>
    /// <param name="count">The number of signals to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The signals received so far, in delivery order.</returns>
    public async Task<IReadOnlyList<ChangeSignal>> Received(int count, CancellationToken ct)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (received.Count >= count)
            {
                return [.. received];
            }

            waiters.Add((count, reached));
        }

        await reached.Task.WaitAsync(WaitBound, ct);
        return Signals;
    }
}
