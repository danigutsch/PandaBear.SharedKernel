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
/// the first load. Signals of other topics do not count. A refresh is an enhanced navigation to the address of the page, so the page
/// is rendered again on the server and patched into the document. The refresh keeps this island and gives it new parameters: changed
/// <see cref="Topics"/> replace the subscription, and a changed <see cref="Position"/> is checked again.
/// </para>
/// <para>
/// A new enhanced navigation aborts the one in flight. The island therefore asks its script in the browser for the refresh, and the
/// script waits while an enhanced form post or navigation of the page is in flight: the page gets the answer to its form, and one
/// refresh follows it. The script is a static web asset of this package. Where it cannot be loaded the island logs that once and calls
/// <see cref="NavigationManager.Refresh(bool)"/> itself, which can overtake a form post.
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
    private const string ScriptPath = "./_content/PandaBear.SharedKernel.Blazor/PandaBear.SharedKernel.Blazor.lib.module.js";
    private const string ImportIdentifier = "import";
    private const string RefreshIdentifier = "refresh";

    private HashSet<ChangeTopic> _subscribedTopics = [];
    private Task<IJSObjectReference?> _script = Task.FromResult<IJSObjectReference?>(null);
    private IDisposable? _subscription;
    private ITimer? _window;
    private ITimer? _fallback;
    private TimeSpan _runningFallbackInterval;
    private long _checkedPosition;
    private bool _interactive;
    private bool _signalInWindow;
    private bool _timedInWindow;
    private bool _waiting;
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
    private IJSRuntime Browser { get; set; } = default!;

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
        _ = Release(_script);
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
    }

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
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
            await RefreshWhenPositionMoved().ConfigureAwait(true);
        }
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        _interactive = true;
        _script = Import();
        Subscribe();
        RestartFallback();
        await RefreshWhenPositionMoved().ConfigureAwait(true);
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

    private static async Task Release(Task<IJSObjectReference?> script)
    {
        try
        {
            if (await script.ConfigureAwait(false) is { } module)
            {
                await module.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (CanReport(exception))
        {
            // WHY: the circuit is gone or the script never loaded, so the browser holds nothing to release.
        }
    }

    private async Task<IJSObjectReference?> Import()
    {
        try
        {
            return await Browser.InvokeAsync<IJSObjectReference>(ImportIdentifier, ScriptPath).ConfigureAwait(true);
        }
        catch (JSException exception)
        {
            var errorType = exception.GetType();
            LiveRefreshLog.ScriptUnavailable(Logger, exception, errorType.FullName ?? errorType.Name);
            return null;
        }
    }

    private async Task RefreshWhenPositionMoved()
    {
        _checkedPosition = Position;
        if (Signals.ChangedSince(Position, _subscribedTopics))
        {
            await OnSignal(timed: false).ConfigureAwait(true);
        }
    }

    private async ValueTask OnSignalReceived(ChangeSignal signal, CancellationToken cancellationToken) =>
        await InvokeAsync(async () => await OnSignal(timed: false).ConfigureAwait(true)).ConfigureAwait(false);

    private async Task OnSignal(bool timed)
    {
        if (_disposed)
        {
            return;
        }

        if (_window is not null)
        {
            _signalInWindow = true;
            _timedInWindow |= timed;
            return;
        }

        await Refresh(timed).ConfigureAwait(true);
    }

    private async Task OnWindowEnd()
    {
        if (_disposed)
        {
            return;
        }

        _window?.Dispose();
        _window = null;
        if (_signalInWindow)
        {
            var timed = _timedInWindow;
            _signalInWindow = false;
            _timedInWindow = false;
            await Refresh(timed).ConfigureAwait(true);
        }
    }

    private async Task Refresh(bool timed)
    {
        if (Coalesce > TimeSpan.Zero)
        {
            _window = TimeProvider.CreateTimer(_ => _ = InvokeAsync(OnWindowEnd), null, Coalesce, Timeout.InfiniteTimeSpan);
        }

        // WHY: while a refresh waits for a navigation in flight, further signals leave the fallback running, so that they cannot put
        // off the timed request that gives up on a navigation whose end the browser never reports.
        if (timed || !_waiting)
        {
            RestartFallback();
        }

        try
        {
            var script = await _script.ConfigureAwait(true);
            if (_disposed)
            {
                return;
            }

            if (script is null)
            {
                Navigation.Refresh();
            }
            else
            {
                _waiting = !await script.InvokeAsync<bool>(RefreshIdentifier, timed).ConfigureAwait(true);
            }
        }
        catch (JSDisconnectedException)
        {
            // WHY: the circuit is gone, so there is no page left to refresh.
        }
        catch (ObjectDisposedException)
        {
            // WHY: the renderer or the circuit was disposed while the signal was on its way.
        }
        catch (OperationCanceledException)
        {
            // WHY: the circuit ended while the browser was asked.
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
            _fallback = TimeProvider.CreateTimer(_ => _ = InvokeAsync(async () => await OnSignal(timed: true).ConfigureAwait(true)), null, FallbackInterval, Timeout.InfiniteTimeSpan);
        }
    }
}
