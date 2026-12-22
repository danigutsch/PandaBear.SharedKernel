using System.Collections.Concurrent;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.IntegrationTesting;

/// <summary>
/// Keeps the last lines each resource of an application logged, so a failed wait or test can say why. It follows every instance of a
/// resource by its own name: the orchestrator runs a resource with replicas as several instances, and Aspire's log stream for the whole
/// resource does not stop when its reader is cancelled.
/// </summary>
internal sealed class ResourceLogTail : IAsyncDisposable
{
    private const int Kept = 50;

    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _lines = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _followed = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentBag<Task> _watchers = [];
    private Task _discovery = Task.CompletedTask;

    private ResourceLogTail()
    {
    }

    /// <summary>Starts watching the logs of every resource instance the application reports.</summary>
    /// <param name="logs">The application's resource logger service.</param>
    /// <param name="notifications">The application's resource notifications; each instance reports its state under its own name.</param>
    /// <param name="resources">The resources; the lines of all instances of a resource are kept under its name.</param>
    /// <returns>The tail; dispose it to stop watching.</returns>
    public static ResourceLogTail Watch(ResourceLoggerService logs, ResourceNotificationService notifications, IEnumerable<IResource> resources)
    {
        var tail = new ResourceLogTail();
        foreach (var resource in resources)
        {
            _ = tail._lines.GetOrAdd(resource.Name, _ => new ConcurrentQueue<string>());
        }

        tail._discovery = Task.Run(async () => await tail.FollowEachInstance(logs, notifications, tail._stop.Token).ConfigureAwait(false));
        return tail;
    }

    /// <summary>The last lines a resource logged.</summary>
    /// <param name="resourceName">The resource.</param>
    /// <returns>The lines, oldest first; empty for a resource that is not watched.</returns>
    public IReadOnlyList<string> Lines(string resourceName) => _lines.TryGetValue(resourceName, out var lines) ? [.. lines] : [];

    /// <summary>Gets the latest published lines, including any the background watcher has yet to consume.</summary>
    /// <param name="logs">The application's resource logger service.</param>
    /// <param name="resource">The resource whose backlog to read.</param>
    /// <returns>At most 50 lines in publication order.</returns>
    /// <remarks>
    /// Unlike the watch, Aspire's read of every instance's backlog ends by itself once each instance's backlog is read, so it needs no
    /// cancellation.
    /// </remarks>
    public static async Task<IReadOnlyList<string>> ReadAvailable(ResourceLoggerService logs, IResource resource)
    {
        var lines = new Queue<string>(Kept);
        await foreach (var batch in logs.GetAllAsync(resource).ConfigureAwait(false))
        {
            foreach (var line in batch)
            {
                if (lines.Count == Kept)
                {
                    _ = lines.Dequeue();
                }

                lines.Enqueue(FormatLine(line));
            }
        }

        return [.. lines];
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        try
        {
            // WHY: The discovery adds no watcher once it has ended, so the watchers are complete after it.
            await _discovery.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopping the watch is the expected end.
        }

        try
        {
            await Task.WhenAll(_watchers).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopping the watch is the expected end.
        }

        _stop.Dispose();
    }

    /// <summary>Follows the log of each resource instance once the application reports it, until the tail is disposed.</summary>
    /// <param name="logs">The application's resource logger service.</param>
    /// <param name="notifications">The application's resource notifications.</param>
    /// <param name="ct">Cancelled when the tail is disposed.</param>
    /// <returns>A task that ends when the tail is disposed.</returns>
    private async Task FollowEachInstance(ResourceLoggerService logs, ResourceNotificationService notifications, CancellationToken ct)
    {
        // WHY: Each instance reports its state under the name the orchestrator gave it (the resource name with a suffix), and its log stream
        // has the same name. The watch of one name stops when it is cancelled; the watch of a whole resource with several instances
        // does not, so it is never used.
        await foreach (var resourceEvent in notifications.WatchAsync(ct).ConfigureAwait(false))
        {
            if (_followed.TryAdd(resourceEvent.ResourceId, 0))
            {
                var lines = _lines.GetOrAdd(resourceEvent.Resource.Name, _ => new ConcurrentQueue<string>());
                var instance = resourceEvent.ResourceId;
                _watchers.Add(Task.Run(async () => await Follow(logs, instance, lines, ct).ConfigureAwait(false), CancellationToken.None));
            }
        }
    }

    private static async Task Follow(ResourceLoggerService logs, string instance, ConcurrentQueue<string> lines, CancellationToken ct)
    {
        await foreach (var batch in logs.WatchAsync(instance).WithCancellation(ct).ConfigureAwait(false))
        {
            foreach (var line in batch)
            {
                lines.Enqueue(FormatLine(line));
                while (lines.Count > Kept)
                {
                    _ = lines.TryDequeue(out _);
                }
            }
        }
    }

    private static string FormatLine(LogLine line) => (line.IsErrorMessage ? "err: " : string.Empty) + line.Content;
}
