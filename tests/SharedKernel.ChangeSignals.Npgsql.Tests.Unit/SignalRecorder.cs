namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>A subscriber that keeps what it receives until a marker signal, which a test publishes after everything it wants to read.</summary>
/// <param name="marker">The topic that ends the recording.</param>
internal sealed class SignalRecorder(ChangeTopic marker)
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(60);

    private readonly Lock gate = new();
    private readonly List<string> received = [];
    private readonly TaskCompletionSource marked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The handler to subscribe with.</summary>
    /// <param name="signal">The delivered signal.</param>
    /// <param name="ct">The token of the subscription.</param>
    /// <returns>A completed task.</returns>
    public ValueTask Handle(ChangeSignal signal, CancellationToken ct)
    {
        if (!signal.IsCatchUp && signal.Topic == marker)
        {
            _ = marked.TrySetResult();
            return ValueTask.CompletedTask;
        }

        lock (gate)
        {
            received.Add(Describe(signal));
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Waits for the marker.</summary>
    /// <param name="ct">The token of the test.</param>
    /// <returns>
    /// The signals received before the marker in delivery order, each as text: <c>catch-up</c>, <c>channel</c> for a signal
    /// without a key, or <c>channel:key</c>.
    /// </returns>
    public async Task<IReadOnlyList<string>> UntilMarker(CancellationToken ct)
    {
        await marked.Task.WaitAsync(WaitBound, ct);
        lock (gate)
        {
            return [.. received];
        }
    }

    private static string Describe(ChangeSignal signal) => signal switch
    {
        { IsCatchUp: true } => "catch-up",
        { Topic.Key: null } => signal.Topic.Channel,
        _ => $"{signal.Topic.Channel}:{signal.Topic.Key}",
    };
}
