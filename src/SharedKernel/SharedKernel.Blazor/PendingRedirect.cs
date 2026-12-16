// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

namespace SharedKernel.Blazor;

/// <summary>
/// The redirect that an edit page announces after a save: the page tells the user that it will leave in a moment, and the user can stay
/// instead. Closing the page ends the wait, so a page that was left never navigates later.
/// </summary>
/// <remarks>
/// Call <see cref="Reset"/> before a save, <see cref="Wait"/> after a successful one and navigate when it returns <see langword="true"/>,
/// show a "stay on this page" button while <see cref="IsPending"/> that calls <see cref="Cancel"/>, and dispose it with the page. The wait
/// uses the <see cref="TimeProvider"/> you pass, so tests advance it. Use it on the renderer's synchronization context.
/// </remarks>
public sealed class PendingRedirect : IAsyncDisposable
{
    private readonly TimeSpan _delay;
    private CancellationTokenSource? _wait;
    private bool _closed;

    /// <summary>Initializes the redirect.</summary>
    /// <param name="delay">How long the page announces the redirect before it leaves; it must be positive.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="delay"/> is zero or negative.</exception>
    public PendingRedirect(TimeSpan delay)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(delay, TimeSpan.Zero);
        _delay = delay;
    }

    /// <summary>
    /// Gets whether the page waits to redirect, and stays <see langword="true"/> after the wait ended in favor of the redirect, so the
    /// announcement does not disappear before the navigation; <see cref="Cancel"/> and <see cref="Reset"/> clear it.
    /// </summary>
    public bool IsPending { get; private set; }

    /// <summary>Gets whether the user chose to stay on the page.</summary>
    public bool IsCancelled { get; private set; }

    /// <summary>Announces the redirect and waits for it.</summary>
    /// <param name="clock">The clock that decides when the wait is over.</param>
    /// <returns><see langword="true"/> when the page may redirect; <see langword="false"/> when the user stayed or had already left the page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="clock"/> is null.</exception>
    public async Task<bool> Wait(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (_closed)
        {
            return false;
        }

        _wait = new CancellationTokenSource();
        var stay = _wait.Token;
        IsPending = true;
        IsCancelled = false;
        try
        {
            await Task.Delay(_delay, clock, stay).ConfigureAwait(true);
            return !stay.IsCancellationRequested;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            await EndWait().ConfigureAwait(true);
        }
    }

    /// <summary>Ends the wait and keeps the user on the page.</summary>
    /// <returns>A task that completes when the wait has ended.</returns>
    public async Task Cancel()
    {
        IsPending = false;
        IsCancelled = true;
        await EndWait().ConfigureAwait(true);
    }

    /// <summary>Forgets the last redirect before a new save.</summary>
    public void Reset()
    {
        IsPending = false;
        IsCancelled = false;
    }

    /// <summary>Ends the wait because the page closed; a later <see cref="Wait"/> does not redirect.</summary>
    /// <returns>A task that completes when the wait has ended.</returns>
    public async ValueTask DisposeAsync()
    {
        _closed = true;
        await EndWait().ConfigureAwait(true);
    }

    private async Task EndWait()
    {
        var wait = _wait;
        if (wait is null)
        {
            return;
        }

        _wait = null;
        await wait.CancelAsync().ConfigureAwait(true);
        wait.Dispose();
    }
}
