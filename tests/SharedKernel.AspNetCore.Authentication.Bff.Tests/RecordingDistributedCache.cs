using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Distributed;

namespace SharedKernel.AspNetCore.Authentication.Bff.Tests;

/// <summary>
/// A dictionary-backed distributed cache that keeps entries until removed and records each entry's options. Given a clock,
/// it refuses an absolute expiration that is not in the future, as <c>MemoryDistributedCache</c>, Redis and SQL Server do.
/// </summary>
/// <param name="time">The clock that checks absolute expirations, or <see langword="null" /> to accept any.</param>
internal sealed class RecordingDistributedCache(TimeProvider? time = null) : IDistributedCache
{
    /// <summary>Stored entries by key.</summary>
    internal ConcurrentDictionary<string, byte[]> Entries { get; } = new(StringComparer.Ordinal);

    /// <summary>The options of the last write to each key.</summary>
    internal ConcurrentDictionary<string, DistributedCacheEntryOptions> Options { get; } = new(StringComparer.Ordinal);

    /// <summary>An asynchronous read failure to return in tests.</summary>
    internal Exception? GetFailure { get; set; }

    /// <summary>An asynchronous write failure to return in tests.</summary>
    internal Exception? SetFailure { get; set; }

    /// <summary>A replacement removal operation for synchronous or asynchronous failure tests.</summary>
    internal Func<Task>? RemoveOverride { get; set; }

    /// <inheritdoc />
    public byte[]? Get(string key)
    {
        return Entries.TryGetValue(key, out var value) ? value : null;
    }

    /// <inheritdoc />
    public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        return GetFailure is { } failure ? Task.FromException<byte[]?>(failure) : Task.FromResult(Get(key));
    }

    /// <inheritdoc />
    public void Refresh(string key)
    {
    }

    /// <inheritdoc />
    public Task RefreshAsync(string key, CancellationToken token = default)
    {
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Remove(string key)
    {
        Entries.TryRemove(key, out _);
        Options.TryRemove(key, out _);
    }

    /// <inheritdoc />
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "SKSTYLE021:Await a returned task", Justification = "The double must let an override throw synchronously to model a cache that fails before it returns a task.")]
    public Task RemoveAsync(string key, CancellationToken token = default)
    {
        if (RemoveOverride is { } removal)
        {
            return removal();
        }

        Remove(key);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
    {
        if (time is not null && options.AbsoluteExpiration <= time.GetUtcNow())
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.AbsoluteExpiration, "The absolute expiration value must be in the future.");
        }

        Entries[key] = value;
        Options[key] = options;
    }

    /// <inheritdoc />
    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
    {
        if (SetFailure is { } failure)
        {
            return Task.FromException(failure);
        }

        Set(key, value, options);
        return Task.CompletedTask;
    }
}
