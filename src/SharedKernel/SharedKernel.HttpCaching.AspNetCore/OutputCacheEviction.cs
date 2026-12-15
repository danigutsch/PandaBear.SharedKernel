using Microsoft.AspNetCore.OutputCaching;

namespace SharedKernel.HttpCaching.AspNetCore;

/// <summary>Evicts cached responses by tag after the content they hold has changed.</summary>
public static class OutputCacheEviction
{
    /// <summary>
    /// Evicts every cached response that carries a tag, and reports a failure instead of throwing it.
    /// </summary>
    /// <remarks>
    /// Call it after the change is saved. The change cannot be undone by a cache problem, so a store failure must not fail the
    /// request; the host logs the result and counts it, and the cached responses age out by their freshness. The eviction does
    /// not take a cancellation token: a request that is cancelled after the save still has to clear the cache.
    /// </remarks>
    /// <param name="store">The output cache store.</param>
    /// <param name="tag">The tag that the cached responses were stored with.</param>
    /// <returns>The outcome; log only the type of <see cref="OutputCacheEvictionResult.Failure" />.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="tag" /> is empty or white-space.</exception>
    public static async ValueTask<OutputCacheEvictionResult> TryEvictByTag(this IOutputCacheStore store, string tag)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);

        try
        {
            await store.EvictByTagAsync(tag, CancellationToken.None).ConfigureAwait(false);
            return new OutputCacheEvictionResult(null);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new OutputCacheEvictionResult(exception);
        }
    }
}
