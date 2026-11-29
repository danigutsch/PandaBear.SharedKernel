namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>
/// Counts permits in fixed windows kept in a store that every replica of a host shares, so the replicas enforce one allowance per
/// partition instead of one each.
/// </summary>
/// <remarks>
/// <see cref="AspNetCoreRateLimitingExtensions.AddSharedRemoteIpFixedWindowPolicy"/> spends from the store that is registered as this
/// service. An implementation answers quickly or throws <see cref="SharedFixedWindowStoreUnavailableException"/>: the caller then decides
/// on a process-local allowance instead of waiting for the store.
/// </remarks>
public interface ISharedFixedWindowStore
{
    /// <summary>
    /// Adds permits to the count of the key's current window, starting a window of the given length when none is open.
    /// </summary>
    /// <param name="key">The store key of one policy partition. It never holds the raw partition value, such as a client address.</param>
    /// <param name="permits">The number of permits to add; zero reads the count.</param>
    /// <param name="window">The length of a window; at least one millisecond.</param>
    /// <param name="ct">Cancels the wait for the store.</param>
    /// <returns>The window's count including these permits, and the time until the window resets.</returns>
    /// <exception cref="SharedFixedWindowStoreUnavailableException">The store did not answer in time or failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    ValueTask<SharedFixedWindowCount> Increment(string key, int permits, TimeSpan window, CancellationToken ct);
}
