using StackExchange.Redis;

namespace SharedKernel.AspNetCore.RateLimiting.Redis;

/// <summary>Counts shared fixed windows in Redis with one atomic script per decision.</summary>
/// <remarks>
/// The script adds the permits to the key with <c>INCRBY</c> and gives a key without an expiry the window as a millisecond expiry
/// with <c>PEXPIRE</c>, so the first permit of a window starts it and Redis removes the key when it ends. A key left without an expiry
/// gets one too. Every replica runs the same script, so Redis serializes their increments and none can overspend a window. A command
/// that fails, or does not answer within <see cref="CommandTimeout"/>, is reported as <see cref="SharedFixedWindowStoreUnavailableException"/>.
/// <para>
/// The first connection is not part of that timeout. A store that owns its connection gives it a budget of its own, the client's
/// connect timeout, counted from the moment the connection starts: at host start through <see cref="StartConnecting"/>, otherwise on
/// the first decision. A decision that arrives inside the budget waits for the connection and is then counted in Redis. When the
/// budget ends without a connection, the waiting decisions and every later one are reported as unavailable at once, and the client
/// keeps reconnecting in the background.
/// </para>
/// </remarks>
internal sealed class RedisSharedFixedWindowStore : ISharedFixedWindowStore, IAsyncDisposable, IDisposable
{
    /// <summary>The longest a decision waits for an answer from Redis, once the first connection is over, before the caller falls back.</summary>
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan ConnectionPollInterval = TimeSpan.FromMilliseconds(20);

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
    private readonly TimeSpan _connectBudget;
    private readonly bool _ownsConnection;
    private readonly string _keyPrefix;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _gate = new();
    private Task<IConnectionMultiplexer>? _connection;
    private long _connectionStarted;
    private volatile bool _disposed;

    /// <summary>
    /// Creates a store that owns its connection and connects to Redis with the given options when <see cref="StartConnecting"/> is
    /// called or on its first decision.
    /// </summary>
    /// <param name="options">
    /// The client options; the registration sets them to fail fast. Their connect timeout is the budget of the first connection.
    /// </param>
    /// <param name="keyPrefix">The application-owned prefix of every key.</param>
    /// <param name="timeProvider">The clock of the command timeout.</param>
    internal RedisSharedFixedWindowStore(ConfigurationOptions options, string keyPrefix, TimeProvider timeProvider)
        : this(
            async () => await ConnectionMultiplexer.ConnectAsync(options).ConfigureAwait(false),
            TimeSpan.FromMilliseconds(options.ConnectTimeout),
            ownsConnection: true,
            keyPrefix,
            timeProvider)
    {
        Options = options;
    }

    /// <summary>Creates a store on a connection that the caller owns and connected; it has no budget for a first connection.</summary>
    /// <param name="connection">The connection.</param>
    /// <param name="keyPrefix">The application-owned prefix of every key.</param>
    /// <param name="timeProvider">The clock of the command timeout.</param>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="keyPrefix"/> is empty or white-space.</exception>
    internal RedisSharedFixedWindowStore(IConnectionMultiplexer connection, string keyPrefix, TimeProvider timeProvider)
        : this(() => Task.FromResult(connection), TimeSpan.Zero, ownsConnection: false, keyPrefix, timeProvider)
    {
        ArgumentNullException.ThrowIfNull(connection);
    }

    private RedisSharedFixedWindowStore(
        Func<Task<IConnectionMultiplexer>> connect, TimeSpan connectBudget, bool ownsConnection, string keyPrefix, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPrefix);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _connect = connect;
        _connectBudget = connectBudget;
        _ownsConnection = ownsConnection;
        _keyPrefix = keyPrefix;
        _timeProvider = timeProvider;
    }

    /// <summary>Gets the client options of a store that owns its connection, or <see langword="null"/> for a store on the caller's connection.</summary>
    internal ConfigurationOptions? Options { get; }

    /// <summary>
    /// Starts the first connection without waiting for it, so its budget runs before the first decision arrives. A connection that
    /// is already started or established stays as it is, and a disposed store starts none.
    /// </summary>
    internal void StartConnecting()
    {
        if (!_disposed)
        {
            _ = Connection();
        }
    }

    /// <inheritdoc />
    public async ValueTask<SharedFixedWindowCount> Increment(string key, int permits, TimeSpan window, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegative(permits);
        ArgumentOutOfRangeException.ThrowIfLessThan(window, TimeSpan.FromMilliseconds(1));
        ct.ThrowIfCancellationRequested();

        var (connecting, started) = Connection();
        Task<RedisResult>? evaluation = null;
        RedisResult result;
        try
        {
            var connection = connecting.IsCompletedSuccessfully
                ? await connecting.ConfigureAwait(false)
                : await FirstConnection(connecting, started, ct).ConfigureAwait(false);
            evaluation = connection.GetDatabase().ScriptEvaluateAsync(
                Script, [new RedisKey(_keyPrefix + key)], [(long)Math.Ceiling(window.TotalMilliseconds), permits]);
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
    private static void Observe(Task<RedisResult>? evaluation) =>
        _ = evaluation?.ContinueWith(
            static task => task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    // Waits for a first connection that is still under way, for what is left of its budget.
    private async Task<IConnectionMultiplexer> FirstConnection(Task<IConnectionMultiplexer> connecting, long started, CancellationToken ct)
    {
        var remaining = _connectBudget - _timeProvider.GetElapsedTime(started);
        return remaining > TimeSpan.Zero
            ? await connecting.WaitAsync(remaining, _timeProvider, ct).ConfigureAwait(false)
            : throw new TimeoutException("The first Redis connection did not complete within its connect budget.");
    }

    // A connection that failed to start is started again by the next decision, with a new budget.
    private (Task<IConnectionMultiplexer> Connecting, long Started) Connection()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_connection is null || _connection.IsFaulted || _connection.IsCanceled)
            {
                _connectionStarted = _timeProvider.GetTimestamp();
                _connection = Connect(_connectionStarted);
            }

            return (_connection, _connectionStarted);
        }
    }

    // AbortOnConnectFail = false makes the client return while it is still connecting, as soon as the server refuses a connection.
    // The first connection keeps the rest of its budget, so a server that comes up a moment after the host is not an outage.
    private async Task<IConnectionMultiplexer> Connect(long started)
    {
        var connection = await _connect().ConfigureAwait(false);
        while (!connection.IsConnected && !_disposed && _timeProvider.GetElapsedTime(started) < _connectBudget)
        {
            await Task.Delay(ConnectionPollInterval, _timeProvider).ConfigureAwait(false);
        }

        return connection;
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
