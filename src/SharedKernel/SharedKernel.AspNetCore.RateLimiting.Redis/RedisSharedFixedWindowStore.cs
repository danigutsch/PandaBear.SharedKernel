using StackExchange.Redis;

namespace SharedKernel.AspNetCore.RateLimiting.Redis;

/// <summary>Counts shared fixed windows in Redis with one atomic script per decision.</summary>
/// <remarks>
/// The script adds the permits to the key with <c>INCRBY</c> and gives a key without an expiry the window as a millisecond expiry
/// with <c>PEXPIRE</c>, so the first permit of a window starts it and Redis removes the key when it ends. A key left without an expiry
/// gets one too. Every replica runs the same script, so Redis serializes their increments and none can overspend a window. A command
/// that fails, or does not answer within <see cref="CommandTimeout"/>, is reported as <see cref="SharedFixedWindowStoreUnavailableException"/>.
/// </remarks>
internal sealed class RedisSharedFixedWindowStore : ISharedFixedWindowStore, IAsyncDisposable, IDisposable
{
    /// <summary>The longest a decision waits for Redis, including the first connection, before the caller falls back.</summary>
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromMilliseconds(250);

    private const string Script = """
        local count = redis.call('INCRBY', KEYS[1], ARGV[2])
        local remaining = redis.call('PTTL', KEYS[1])
        if remaining < 0 then
            redis.call('PEXPIRE', KEYS[1], ARGV[1])
            remaining = tonumber(ARGV[1])
        end
        return { count, remaining }
        """;

    private readonly Func<Task<IConnectionMultiplexer>> _connect;
    private readonly bool _ownsConnection;
    private readonly string _keyPrefix;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _gate = new();
    private Task<IConnectionMultiplexer>? _connection;
    private bool _disposed;

    /// <summary>Creates a store that connects to Redis with the given options on its first decision and owns the connection.</summary>
    /// <param name="options">The client options; the registration sets them to fail fast.</param>
    /// <param name="keyPrefix">The application-owned prefix of every key.</param>
    /// <param name="timeProvider">The clock of the command timeout.</param>
    internal RedisSharedFixedWindowStore(ConfigurationOptions options, string keyPrefix, TimeProvider timeProvider)
        : this(async () => await ConnectionMultiplexer.ConnectAsync(options).ConfigureAwait(false), ownsConnection: true, keyPrefix, timeProvider)
    {
        Options = options;
    }

    /// <summary>Creates a store on a connection that the caller owns.</summary>
    /// <param name="connection">The connection.</param>
    /// <param name="keyPrefix">The application-owned prefix of every key.</param>
    /// <param name="timeProvider">The clock of the command timeout.</param>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="keyPrefix"/> is empty or white-space.</exception>
    internal RedisSharedFixedWindowStore(IConnectionMultiplexer connection, string keyPrefix, TimeProvider timeProvider)
        : this(() => Task.FromResult(connection), ownsConnection: false, keyPrefix, timeProvider)
    {
        ArgumentNullException.ThrowIfNull(connection);
    }

    private RedisSharedFixedWindowStore(Func<Task<IConnectionMultiplexer>> connect, bool ownsConnection, string keyPrefix, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPrefix);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _connect = connect;
        _ownsConnection = ownsConnection;
        _keyPrefix = keyPrefix;
        _timeProvider = timeProvider;
    }

    /// <summary>Gets the client options of a store that owns its connection, or <see langword="null"/> for a store on the caller's connection.</summary>
    internal ConfigurationOptions? Options { get; }

    /// <inheritdoc />
    public async ValueTask<SharedFixedWindowCount> Increment(string key, int permits, TimeSpan window, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegative(permits);
        ArgumentOutOfRangeException.ThrowIfLessThan(window, TimeSpan.FromMilliseconds(1));
        ct.ThrowIfCancellationRequested();

        var evaluation = Evaluate(new RedisKey(_keyPrefix + key), permits, (long)Math.Ceiling(window.TotalMilliseconds));
        RedisResult result;
        try
        {
            result = await evaluation.WaitAsync(CommandTimeout, _timeProvider, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            Observe(evaluation);
            throw new SharedFixedWindowStoreUnavailableException("The Redis fixed-window store did not answer.", exception);
        }
        catch (OperationCanceledException)
        {
            Observe(evaluation);
            throw;
        }

        if (result.Resp2Type != ResultType.Array || (RedisResult[]?)result is not [var count, var remaining])
        {
            throw new SharedFixedWindowStoreUnavailableException("The Redis fixed-window store returned no count.");
        }

        return new SharedFixedWindowCount((long)count, TimeSpan.FromMilliseconds(Math.Max((long)remaining, 0)));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Release() is { } connection)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public void Dispose() => Release()?.Dispose();

    // A command abandoned by the timeout or the caller may still fail later; observe it so it is not an unobserved task exception.
    private static void Observe(Task<RedisResult> evaluation) =>
        _ = evaluation.ContinueWith(
            static task => task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private async Task<RedisResult> Evaluate(RedisKey key, int permits, long windowMilliseconds)
    {
        var connection = await Connection().ConfigureAwait(false);
        return await connection.GetDatabase().ScriptEvaluateAsync(Script, [key], [windowMilliseconds, permits]).ConfigureAwait(false);
    }

    // A connection that failed to start is started again by the next decision.
    private Task<IConnectionMultiplexer> Connection()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_connection is null || _connection.IsFaulted || _connection.IsCanceled)
            {
                _connection = _connect();
            }

            return _connection;
        }
    }

    // Returns the owned connection when it is ready to dispose; one that is still connecting is disposed once it connects.
    private IConnectionMultiplexer? Release()
    {
        Task<IConnectionMultiplexer>? connection;
        lock (_gate)
        {
            if (_disposed)
            {
                return null;
            }

            _disposed = true;
            connection = _connection;
        }

        if (!_ownsConnection || connection is null)
        {
            return null;
        }

        if (connection.IsCompletedSuccessfully)
        {
            return connection.Result;
        }

        _ = connection.ContinueWith(
            static task => task.Result.Dispose(),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return null;
    }
}
