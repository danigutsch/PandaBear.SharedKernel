using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using SharedKernel.ChangeSignals;

namespace SharedKernel.Blazor;

/// <summary>
/// Refreshes a statically rendered page when the data it shows changed. Place it on the page with an interactive render mode, pass the
/// <see cref="Topics"/> the page shows and the <see cref="Position"/> the page read from <see cref="IChangeSignals.Position"/> before its
/// query. It renders nothing.
/// </summary>
/// <remarks>
/// <para>
/// The island subscribes after its first interactive render, never while it is prerendered, and then refreshes once when
/// <see cref="IChangeSignals.ChangedSince"/> says that its topics changed after <see cref="Position"/>, which covers a change during
/// the first load. Signals of other topics do not count. A refresh is
/// <see cref="NavigationManager.Refresh(bool)"/> without a full load, so the page is rendered again on the server and patched into the
/// document. The refresh keeps this island and gives it new parameters: changed <see cref="Topics"/> replace the subscription, and a
/// changed <see cref="Position"/> is checked again.
/// </para>
/// <para>
/// The first signal refreshes at once and opens a window of <see cref="Coalesce"/>. Signals inside the window give one more refresh at
/// its end, which opens the next window. Without any signal the page is refreshed every <see cref="FallbackInterval"/>, counted from the
/// last refresh. Times run on the injected <see cref="TimeProvider"/>. The host registers <see cref="IChangeSignals"/> and
/// <see cref="TimeProvider"/>.
/// </para>
/// </remarks>
public sealed class LiveRefresh : ComponentBase, IDisposable
{
    private HashSet<ChangeTopic> _subscribedTopics = [];
    private IDisposable? _subscription;
    private ITimer? _window;
    private ITimer? _fallback;
    private TimeSpan _runningFallbackInterval;
    private long _checkedPosition;
    private bool _interactive;
    private bool _signalInWindow;
    private bool _disposed;

    /// <summary>Gets or sets the topics the page shows; at least one. They are compared by value when the parameters are set again.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyCollection<ChangeTopic> Topics { get; set; } = [];

    /// <summary>
    /// Gets or sets the <see cref="IChangeSignals.Position"/> the page read before it queried its data; never negative. When a signal of
    /// the <see cref="Topics"/> came after it, the data may be stale and the page is refreshed. A position is only valid in the host
    /// instance that gave it.
    /// </summary>
    [Parameter]
    public long Position { get; set; }

    /// <summary>
    /// Gets or sets how long after the last refresh the page is refreshed even without a signal; one minute by default.
    /// <see cref="Timeout.InfiniteTimeSpan"/> turns this off.
    /// </summary>
    [Parameter]
    public TimeSpan FallbackInterval { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Gets or sets the window after a refresh in which further signals are gathered into one more refresh; half a second by default.
    /// <see cref="TimeSpan.Zero"/> refreshes on every signal.
    /// </summary>
    [Parameter]
    public TimeSpan Coalesce { get; set; } = TimeSpan.FromMilliseconds(500);

    [Inject]
    private IChangeSignals Signals { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    [Inject]
    private ILogger<LiveRefresh> Logger { get; set; } = default!;

    /// <inheritdoc />
    public void Dispose()
    {
        _disposed = true;
        _subscription?.Dispose();
        _subscription = null;
        _window?.Dispose();
        _window = null;
        _fallback?.Dispose();
        _fallback = null;
    }

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (Topics is null || Topics.Count == 0)
        {
            throw new InvalidOperationException($"{nameof(LiveRefresh)} needs at least one topic in {nameof(Topics)}.");
        }

        if (Position < 0)
        {
            throw new InvalidOperationException($"{nameof(Position)} of {nameof(LiveRefresh)} must not be negative.");
        }

        if (FallbackInterval <= TimeSpan.Zero && FallbackInterval != Timeout.InfiniteTimeSpan)
        {
            throw new InvalidOperationException(
                $"{nameof(FallbackInterval)} of {nameof(LiveRefresh)} must be positive, or {nameof(Timeout)}.{nameof(Timeout.InfiniteTimeSpan)} to turn it off.");
        }

        if (Coalesce < TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{nameof(Coalesce)} of {nameof(LiveRefresh)} must not be negative.");
        }

        if (!_interactive)
        {
            return;
        }

        var topicsChanged = !_subscribedTopics.SetEquals(Topics);
        if (topicsChanged)
        {
            Subscribe();
        }

        if (FallbackInterval != _runningFallbackInterval)
        {
            RestartFallback();
        }

        if (topicsChanged || Position != _checkedPosition)
        {
            RefreshWhenPositionMoved();
        }
    }

    /// <inheritdoc />
    protected override void OnAfterRender(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        _interactive = true;
        Subscribe();
        RestartFallback();
        RefreshWhenPositionMoved();
    }

    private static bool CanReport(Exception exception) => exception is not OutOfMemoryException
        and not StackOverflowException and not ThreadAbortException;

    private void Subscribe()
    {
        _subscription?.Dispose();
        _subscription = null;
        _subscribedTopics = [.. Topics];
        try
        {
            _subscription = Signals.Subscribe(_subscribedTopics, OnSignalReceived);
        }
        catch (ObjectDisposedException)
        {
            // WHY: the host is shutting down, so no signal will come and the page needs no refresh.
        }
    }

    private void RefreshWhenPositionMoved()
    {
        _checkedPosition = Position;
        if (Signals.ChangedSince(Position, _subscribedTopics))
        {
            OnSignal();
        }
    }

    private async ValueTask OnSignalReceived(ChangeSignal signal, CancellationToken cancellationToken) =>
        await InvokeAsync(OnSignal).ConfigureAwait(false);

    private void OnSignal()
    {
        if (_disposed)
        {
            return;
        }

        if (_window is not null)
        {
            _signalInWindow = true;
            return;
        }

        Refresh();
    }

    private void OnWindowEnd()
    {
        if (_disposed)
        {
            return;
        }

        _window?.Dispose();
        _window = null;
        if (_signalInWindow)
        {
            _signalInWindow = false;
            Refresh();
        }
    }

    private void Refresh()
    {
        if (Coalesce > TimeSpan.Zero)
        {
            _window = TimeProvider.CreateTimer(_ => _ = InvokeAsync(OnWindowEnd), null, Coalesce, Timeout.InfiniteTimeSpan);
        }

        RestartFallback();
        try
        {
            Navigation.Refresh();
        }
        catch (JSDisconnectedException)
        {
            // WHY: the circuit is gone, so there is no page left to refresh.
        }
        catch (ObjectDisposedException)
        {
            // WHY: the renderer or the circuit was disposed while the signal was on its way.
        }
        catch (Exception exception) when (CanReport(exception))
        {
            var errorType = exception.GetType();
            LiveRefreshLog.RefreshFailed(Logger, exception, errorType.FullName ?? errorType.Name);
        }
    }

    private void RestartFallback()
    {
        _fallback?.Dispose();
        _fallback = null;
        _runningFallbackInterval = FallbackInterval;
        if (FallbackInterval != Timeout.InfiniteTimeSpan)
        {
            _fallback = TimeProvider.CreateTimer(_ => _ = InvokeAsync(OnSignal), null, FallbackInterval, Timeout.InfiniteTimeSpan);
        }
    }
}
