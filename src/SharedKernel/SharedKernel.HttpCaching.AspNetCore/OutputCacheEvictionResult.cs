namespace SharedKernel.HttpCaching.AspNetCore;

/// <summary>The outcome of <see cref="OutputCacheEviction.TryEvictByTag" />.</summary>
/// <param name="Failure">The exception the store threw, or <see langword="null" /> when the eviction succeeded.</param>
public sealed record OutputCacheEvictionResult(Exception? Failure)
{
    /// <summary>Gets a value that says whether the store evicted the tag.</summary>
    public bool Succeeded => Failure is null;
}
