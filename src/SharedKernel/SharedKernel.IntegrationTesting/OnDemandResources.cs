using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.IntegrationTesting;

/// <summary>
/// A set of <see cref="OnDemandResource{T}"/> keyed by name: each key starts once, on its first demand, and every caller of that key shares
/// the outcome until the key is released. <see cref="Release"/> disposes one key's value so that its next demand starts it again;
/// disposal disposes every started value.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="start">Starts the value of a key; it follows the rules of <see cref="OnDemandResource{T}"/>'s start delegate.</param>
public sealed class OnDemandResources<T>(Func<string, CancellationToken, Task<T>> start) : IAsyncDisposable
{
    private readonly Dictionary<string, OnDemandResource<T>> _resources = new(StringComparer.Ordinal);
    private readonly List<(string Key, OnDemandResource<T> Resource, Task Released)> _releasing = [];
    private readonly Func<string, CancellationToken, Task<T>> _start = start ?? throw new ArgumentNullException(nameof(start));
    private readonly Lock _gate = new();
    private bool _disposed;

    /// <summary>Gets the value of a key, starting it on the first demand.</summary>
    /// <param name="key">The key, such as a resource name.</param>
    /// <param name="ct">The caller's token; cancelling it abandons only this wait.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// A demand that overlaps a <see cref="Release"/> of the same key either receives the value being released or the key's next start,
    /// never the release's own cancellation or <see cref="ObjectDisposedException"/>. The next start of a key waits until the previous
    /// value of that key is disposed, so a key never has two live values.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="key"/> is blank.</exception>
    /// <exception cref="ObjectDisposedException">The set was disposed.</exception>
    public async Task<T> Get(string key, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        while (true)
        {
            var resource = Current(key);
            Task<T> value;
            try
            {
                value = resource.Get(ct);
            }
            catch (ObjectDisposedException) when (IsReleased(key, resource))
            {
                // WHY: A release disposed this entry between the lookup and the demand; the next entry starts the key again.
                continue;
            }

            return await (value.IsCompletedSuccessfully ? value : AfterRelease(key, resource, value, ct)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Releases a key: a key that never started is left alone, a pending start is cancelled and awaited, and a started value is disposed
    /// once, as <see cref="OnDemandResource{T}.DisposeAsync"/> does. The next demand of the key starts it again, even when this release
    /// failed. Overlapping releases of the same key each wait for every release of it that began before them.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>
    /// A task that completes when the key's value is released. It faults with the failure that disposing the value reports, such as a
    /// failure of the value's own disposal; that failure is not reported again by <see cref="DisposeAsync"/>.
    /// </returns>
    /// <remarks>
    /// Release a key after its borrowers have finished, such as from the <c>DisposeAsync</c> of the collection fixture that owns it. A
    /// release after the set was disposed does nothing: the disposal of the set owns every value.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="key"/> is blank.</exception>
    public async ValueTask Release(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Task[] earlier;
        OnDemandResource<T>? resource = null;
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            earlier = [.. _releasing.Where(entry => string.Equals(entry.Key, key, StringComparison.Ordinal)).Select(static entry => entry.Released)];
            if (!_disposed && _resources.Remove(key, out resource))
            {
                _releasing.Add((key, resource, released.Task));
            }
        }

        try
        {
            if (resource is not null)
            {
                await resource.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            if (resource is not null)
            {
                lock (_gate)
                {
                    _ = _releasing.RemoveAll(entry => ReferenceEquals(entry.Resource, resource));
                }

                released.SetResult();
            }

            // WHY: An earlier release of the key reports its own failure to its own caller.
            await Task.WhenAll(earlier).ConfigureAwait(false);
        }
    }

    /// <summary>Disposes every started value, including values a release is still disposing; failures are reported together after all were attempted.</summary>
    /// <returns>A task that completes when every value was disposed.</returns>
    /// <exception cref="AggregateException">One or more values failed to dispose.</exception>
    [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "Every value is disposed before the failures are reported.")]
    public async ValueTask DisposeAsync()
    {
        OnDemandResource<T>[] resources;
        lock (_gate)
        {
            _disposed = true;
            resources = [.. _resources.Values, .. _releasing.Select(static entry => entry.Resource)];
        }

        var failures = new List<Exception>();
        foreach (var resource in resources)
        {
            try
            {
                // WHY: A value that a release is disposing completes here with that disposal, whose failure the release reports.
                await resource.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                failures.Add(failure);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("Disposing the on-demand resources failed.", failures);
        }
    }

    private OnDemandResource<T> Current(string key)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_resources.TryGetValue(key, out var current))
            {
                return current;
            }

            Task[] releasing = [.. _releasing.Where(entry => string.Equals(entry.Key, key, StringComparison.Ordinal)).Select(static entry => entry.Released)];
            OnDemandResource<T> resource = releasing.Length == 0
                ? new(async token => await _start(key, token).ConfigureAwait(false))
                : new(async token => await StartAfter(Task.WhenAll(releasing), key, token).ConfigureAwait(false));
            _resources.Add(key, resource);
            return resource;
        }
    }

    private bool IsReleased(string key, OnDemandResource<T> resource)
    {
        lock (_gate)
        {
            return !_disposed && !(_resources.TryGetValue(key, out var current) && ReferenceEquals(current, resource));
        }
    }

    private async Task<T> AfterRelease(string key, OnDemandResource<T> resource, Task<T> value, CancellationToken ct)
    {
        try
        {
            return await value.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && IsReleased(key, resource))
        {
            // WHY: The release cancelled the start this caller waited for; the caller did not ask for that, so it waits for the next start.
            return await Get(key, ct).ConfigureAwait(false);
        }
    }

    private async Task<T> StartAfter(Task previous, string key, CancellationToken token)
    {
        // WHY: The previous value's release reports its own failure; the next start only waits for it to end.
        await previous.WaitAsync(token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        token.ThrowIfCancellationRequested();
        return await _start(key, token).ConfigureAwait(false);
    }
}
