using System.Collections.Concurrent;

namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>A shared fixed-window store kept in memory, which several limiters or hosts can share as replicas share Redis.</summary>
internal sealed class InMemorySharedFixedWindowStore : ISharedFixedWindowStore
{
    private readonly ConcurrentDictionary<string, long> _counts = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _keys = new();
    private int _increments;

    /// <summary>Gets or sets whether the store answers; an unavailable store throws <see cref="SharedFixedWindowStoreUnavailableException"/>.</summary>
    public bool Available { get; set; } = true;

    /// <summary>Gets or sets the time the store reports until each window resets.</summary>
    public TimeSpan ResetsIn { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets a task that each increment waits for before it answers, so a test can hold a decision in flight.</summary>
    public Task Gate { get; set; } = Task.CompletedTask;

    /// <summary>Gets how many increments the store answered.</summary>
    public int Increments => Volatile.Read(ref _increments);

    /// <summary>Gets every key the store was asked to count, in order.</summary>
    public IReadOnlyList<string> Keys => [.. _keys];

    /// <inheritdoc />
    public async ValueTask<SharedFixedWindowCount> Increment(string key, int permits, TimeSpan window, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        if (!Available)
        {
            throw new SharedFixedWindowStoreUnavailableException("The test store is unavailable.", new TimeoutException());
        }

        _keys.Enqueue(key);
        Interlocked.Increment(ref _increments);
        var count = _counts.AddOrUpdate(key, permits, (_, current) => current + permits);
        return new SharedFixedWindowCount(count, ResetsIn);
    }
}
