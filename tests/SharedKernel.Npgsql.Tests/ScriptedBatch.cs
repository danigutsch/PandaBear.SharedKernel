namespace SharedKernel.Npgsql.Tests;

/// <summary>Answers leased job batches from a script and records the job names it was asked for.</summary>
internal sealed class ScriptedBatch(IReadOnlyList<int> counts, Exception? failure = null)
{
    private readonly Queue<int> pending = new(counts);
    private readonly Lock gate = new();
    private readonly List<string> calls = [];

    /// <summary>Gets the job names of the batches that ran, in order.</summary>
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (gate)
            {
                return [.. calls];
            }
        }
    }

    /// <summary>Records the call, then throws the scripted failure or returns the next scripted count, and zero when the script ends.</summary>
    public ValueTask<int> Next(string jobName)
    {
        lock (gate)
        {
            calls.Add(jobName);
            if (failure is not null)
            {
                throw failure;
            }

            return ValueTask.FromResult(pending.TryDequeue(out var count) ? count : 0);
        }
    }
}
