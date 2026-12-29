namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>
/// A connection without a database. Every attempt to open succeeds unless a test said how it ends, and a wait lasts until the
/// test ends it or the listener stops. It keeps a journal of what the listener asked of it.
/// </summary>
internal sealed class FakeListenerConnection : IChangeListenerConnection
{
    private const int JournalBound = 100;

    private readonly Lock gate = new();
    private readonly Queue<Func<CancellationToken, Task>> attempts = new();
    private readonly List<string> journal = [];
    private readonly Checkpoint opening = new();
    private readonly Checkpoint waiting = new();
    private Action<string, string> notice = static (_, _) => { };
    private TaskCompletionSource wait = new();

    /// <summary>Gets what the listener asked of the connection, in order: <c>open</c>, <c>wait</c> with its timeout, <c>close</c> and <c>dispose</c>.</summary>
    public IReadOnlyList<string> Journal
    {
        get
        {
            lock (gate)
            {
                return [.. journal];
            }
        }
    }

    /// <summary>Lets the next attempt to open that has no ending yet fail.</summary>
    /// <param name="failure">The failure of that attempt.</param>
    public void OpenFails(Exception failure) => Next(_ => Task.FromException(failure));

    /// <summary>Lets the next attempt to open that has no ending yet last until the listener stops.</summary>
    public void OpenHangs() => Next(static async ct => await new TaskCompletionSource().Task.WaitAsync(ct));

    /// <summary>Waits until the listener tried to open <paramref name="count"/> times.</summary>
    /// <param name="count">The number of attempts to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>A task that ends when that attempt began.</returns>
    public async Task Opening(int count, CancellationToken ct) => await opening.Reached(count, ct);

    /// <summary>Waits until the listener began <paramref name="count"/> waits for notices.</summary>
    /// <param name="count">The number of waits to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>A task that ends when that wait began.</returns>
    public async Task Waiting(int count, CancellationToken ct) => await waiting.Reached(count, ct);

    /// <summary>Delivers a notice to the listener, as PostgreSQL does during a wait.</summary>
    /// <param name="channel">The channel of the notice.</param>
    /// <param name="payload">The payload, which is empty for a notice without one.</param>
    public void Notify(string channel, string payload)
    {
        Action<string, string> current;
        lock (gate)
        {
            current = notice;
        }

        current(channel, payload);
    }

    /// <summary>Ends the running wait without a notice, as its timeout does.</summary>
    public void TimeOut() => Running().SetResult();

    /// <summary>Ends the running wait with a failure, as a lost connection does.</summary>
    /// <param name="failure">The failure of the wait.</param>
    public void Lose(Exception failure) => Running().SetException(failure);

    /// <inheritdoc />
    public async Task Open(Action<string, string> notice, CancellationToken ct)
    {
        Func<CancellationToken, Task> attempt;
        lock (gate)
        {
            // WHY: a listener that opens without end would fill the memory of the test host; a failure parks it in its delay.
            if (journal.Count >= JournalBound)
            {
                var runaway = new InvalidOperationException("The listener opened its connection more often than any test expects.");
                opening.Fail(runaway);
                waiting.Fail(runaway);
                throw runaway;
            }

            journal.Add("open");
            this.notice = notice;
            attempt = attempts.Count == 0 ? static _ => Task.CompletedTask : attempts.Dequeue();
        }

        opening.Pass();
        await attempt(ct);
    }

    /// <inheritdoc />
    public async Task Wait(TimeSpan timeout, CancellationToken ct)
    {
        Task running;
        lock (gate)
        {
            journal.Add($"wait {timeout}");
            wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            running = wait.Task.WaitAsync(ct);
        }

        waiting.Pass();
        await running;
    }

    /// <inheritdoc />
    public ValueTask Close()
    {
        Record("close");
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose() => Record("dispose");

    private void Next(Func<CancellationToken, Task> attempt)
    {
        lock (gate)
        {
            attempts.Enqueue(attempt);
        }
    }

    private TaskCompletionSource Running()
    {
        lock (gate)
        {
            return wait;
        }
    }

    private void Record(string entry)
    {
        lock (gate)
        {
            journal.Add(entry);
        }
    }
}
