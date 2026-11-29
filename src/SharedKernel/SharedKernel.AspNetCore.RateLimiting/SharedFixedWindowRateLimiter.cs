using System.Threading.RateLimiting;

namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>
/// A fixed-window limiter of one policy partition whose count lives in the shared store, so every replica spends the same allowance.
/// While the store does not answer, the partition falls back to a process-local fixed window with the same limit.
/// </summary>
/// <remarks>
/// <para>
/// A decision needs a store round trip, so <see cref="AttemptAcquireCore"/> refuses without metadata: the ASP.NET Core rate-limiting
/// middleware then awaits <see cref="AcquireAsyncCore"/>. Other callers must use <c>AcquireAsync</c>. The middleware therefore reports
/// shared decisions in its queue metrics, although nothing waits in a queue.
/// </para>
/// <para>
/// The partitioned limiter replenishes the process-local window and evicts the partition once that window is idle and no decision
/// waits for the store. The shared count survives eviction and process restarts until its window expires in the store.
/// </para>
/// </remarks>
internal sealed class SharedFixedWindowRateLimiter : ReplenishingRateLimiter
{
    private readonly string _policyName;
    private readonly string _storeKey;
    private readonly int _permitLimit;
    private readonly TimeSpan _window;
    private readonly ISharedFixedWindowStore _store;
    private readonly SharedFixedWindowTelemetry _telemetry;
    private readonly FixedWindowRateLimiter _fallback;
    private int _pending;

    /// <summary>Creates the limiter of one partition.</summary>
    /// <param name="policyName">The application-owned policy name, reported with each fallback.</param>
    /// <param name="storeKey">The store key of the partition.</param>
    /// <param name="permitLimit">The permits each window allows.</param>
    /// <param name="window">The window length; at least one millisecond.</param>
    /// <param name="store">The shared store.</param>
    /// <param name="telemetry">The shared fixed-window telemetry.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> or <paramref name="storeKey"/> is empty or white-space.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="permitLimit"/> is zero or negative, or <paramref name="window"/> is shorter than one millisecond.
    /// </exception>
    public SharedFixedWindowRateLimiter(
        string policyName,
        string storeKey,
        int permitLimit,
        TimeSpan window,
        ISharedFixedWindowStore store,
        SharedFixedWindowTelemetry telemetry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentException.ThrowIfNullOrWhiteSpace(storeKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permitLimit);
        ArgumentOutOfRangeException.ThrowIfLessThan(window, TimeSpan.FromMilliseconds(1));
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(telemetry);

        _policyName = policyName;
        _storeKey = storeKey;
        _permitLimit = permitLimit;
        _window = window;
        _store = store;
        _telemetry = telemetry;
        _fallback = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,
            QueueLimit = 0,
            AutoReplenishment = false
        });
    }

    /// <inheritdoc />
    public override TimeSpan? IdleDuration => Volatile.Read(ref _pending) > 0 ? null : _fallback.IdleDuration;

    /// <inheritdoc />
    public override bool IsAutoReplenishing => false;

    /// <inheritdoc />
    public override TimeSpan ReplenishmentPeriod => _window;

    /// <inheritdoc />
    public override bool TryReplenish() => _fallback.TryReplenish();

    /// <inheritdoc />
    public override RateLimiterStatistics? GetStatistics() => _fallback.GetStatistics();

    /// <inheritdoc />
    protected override RateLimitLease AttemptAcquireCore(int permitCount) => SharedFixedWindowLease.Deferred;

    /// <inheritdoc />
    protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(permitCount, _permitLimit);

        Interlocked.Increment(ref _pending);
        try
        {
            SharedFixedWindowCount count;
            try
            {
                count = await _store.Increment(_storeKey, permitCount, _window, cancellationToken).ConfigureAwait(false);
            }
            catch (SharedFixedWindowStoreUnavailableException exception)
            {
                _telemetry.Unavailable(_policyName, exception);
                return await _fallback.AcquireAsync(permitCount, cancellationToken).ConfigureAwait(false);
            }

            _telemetry.Answered(_policyName);
            var admitted = permitCount == 0 ? count.Count < _permitLimit : count.Count <= _permitLimit;
            return admitted ? SharedFixedWindowLease.Admitted : new SharedFixedWindowLease(isAcquired: false, count.ResetsIn);
        }
        finally
        {
            Interlocked.Decrement(ref _pending);
        }
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fallback.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    protected override async ValueTask DisposeAsyncCore()
    {
        await _fallback.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsyncCore().ConfigureAwait(false);
    }
}
