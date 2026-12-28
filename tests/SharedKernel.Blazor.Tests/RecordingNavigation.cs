using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Tests;

/// <summary>A <see cref="NavigationManager"/> that counts the refreshes of the page and can fail them.</summary>
internal sealed class RecordingNavigation : NavigationManager
{
    private readonly Lock _gate = new();
    private readonly List<(int Count, TaskCompletionSource Reached)> _waiters = [];
    private int _refreshes;
    private int _forcedLoads;

    /// <summary>Creates the manager on a local address.</summary>
    public RecordingNavigation() => Initialize("http://localhost/", "http://localhost/orders");

    /// <summary>Gets the number of refreshes asked for so far.</summary>
    public int Refreshes => Volatile.Read(ref _refreshes);

    /// <summary>Gets the number of refreshes that asked for a full page load.</summary>
    public int ForcedLoads => Volatile.Read(ref _forcedLoads);

    /// <summary>Gets or sets what a refresh throws; nothing when <see langword="null"/>.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Waits until the given number of refreshes were asked for.</summary>
    /// <param name="count">The number of refreshes.</param>
    /// <returns>A task that completes when the refreshes happened.</returns>
    public Task WaitForRefreshes(int count)
    {
        lock (_gate)
        {
            if (_refreshes >= count)
            {
                return Task.CompletedTask;
            }

            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((count, reached));
            return reached.Task;
        }
    }

    /// <inheritdoc />
    public override void Refresh(bool forceLoad = false)
    {
        TaskCompletionSource[] reached;
        lock (_gate)
        {
            _refreshes++;
            if (forceLoad)
            {
                _forcedLoads++;
            }

            reached = [.. _waiters.Where(waiter => waiter.Count <= _refreshes).Select(waiter => waiter.Reached)];
            _waiters.RemoveAll(waiter => waiter.Count <= _refreshes);
        }

        foreach (var waiter in reached)
        {
            waiter.SetResult();
        }

        if (Failure is not null)
        {
            throw Failure;
        }
    }
}
