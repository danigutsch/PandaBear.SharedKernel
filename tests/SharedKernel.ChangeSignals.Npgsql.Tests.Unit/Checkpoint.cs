namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>Counts how often a loop passed a place and lets a test wait for a pass without sleeping.</summary>
internal sealed class Checkpoint
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(60);

    private readonly Lock gate = new();
    private readonly List<(int Count, TaskCompletionSource Reached)> waiters = [];
    private int passed;
    private Exception? failure;

    /// <summary>Counts one pass and releases the tests that waited for it.</summary>
    public void Pass()
    {
        lock (gate)
        {
            passed++;
            foreach (var (count, reached) in waiters)
            {
                if (passed >= count)
                {
                    _ = reached.TrySetResult();
                }
            }
        }
    }

    /// <summary>Lets every wait for a pass, also a later one, fail.</summary>
    /// <param name="reason">The failure of the waits.</param>
    public void Fail(Exception reason)
    {
        lock (gate)
        {
            failure = reason;
            foreach (var (_, reached) in waiters)
            {
                _ = reached.TrySetException(reason);
            }
        }
    }

    /// <summary>Waits until the place was passed at least <paramref name="count"/> times.</summary>
    /// <param name="count">The number of passes to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>A task that ends with that pass.</returns>
    public async Task Reached(int count, CancellationToken ct)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (failure is not null)
            {
                throw failure;
            }

            if (passed >= count)
            {
                return;
            }

            waiters.Add((count, reached));
        }

        await reached.Task.WaitAsync(WaitBound, ct);
    }
}
