namespace SharedKernel.ChangeSignals.Npgsql.Tests.Integration;

/// <summary>A subscriber that keeps what it receives and lets a test wait for a number of signals without sleeping.</summary>
internal sealed class SignalRecorder
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(60);

    private readonly Lock gate = new();
    private readonly List<ChangeSignal> received = [];
    private readonly List<(int Count, TaskCompletionSource Reached)> waiters = [];

    /// <summary>The handler to subscribe with.</summary>
    /// <param name="signal">The delivered signal.</param>
    /// <param name="ct">The token of the subscription.</param>
    /// <returns>A completed task.</returns>
    public ValueTask Handle(ChangeSignal signal, CancellationToken ct)
    {
        lock (gate)
        {
            received.Add(signal);
            foreach (var (count, reached) in waiters)
            {
                if (received.Count >= count)
                {
                    _ = reached.TrySetResult();
                }
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Waits until at least <paramref name="count"/> signals were received.</summary>
    /// <param name="count">The number of signals to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>
    /// The signals received so far in delivery order, each as text: <c>catch-up</c>, <c>channel</c> for a signal without a
    /// key, or <c>channel:key</c>.
    /// </returns>
    public async Task<IReadOnlyList<string>> Received(int count, CancellationToken ct)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (received.Count < count)
            {
                waiters.Add((count, reached));
            }
            else
            {
                _ = reached.TrySetResult();
            }
        }

        await reached.Task.WaitAsync(WaitBound, ct);
        lock (gate)
        {
            return [.. received.Select(Describe)];
        }
    }

    private static string Describe(ChangeSignal signal) => signal switch
    {
        { IsCatchUp: true } => "catch-up",
        { Topic.Key: null } => signal.Topic.Channel,
        _ => $"{signal.Topic.Channel}:{signal.Topic.Key}",
    };
}
