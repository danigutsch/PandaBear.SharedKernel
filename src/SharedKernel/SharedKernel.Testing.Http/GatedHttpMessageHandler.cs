using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.Testing.Http;

/// <summary>
/// Records each arriving request, with its body buffered, then holds it until <see cref="Release" /> opens the gate and
/// forwards it to the inner handler. Use it to observe code while a request is in flight. Safe for concurrent requests.
/// </summary>
/// <remarks>
/// A held request whose cancellation token fires throws <see cref="OperationCanceledException" />, completes
/// <see cref="Cancelled" /> and, at <see cref="GatedHttpStage.BeforeSend" />, never reaches the inner handler.
/// Disposing the handler fails held requests with <see cref="ObjectDisposedException" /> and disposes the inner handler.
/// <see cref="Match" /> and <see cref="OnlyFirstMatch" /> limit the gate to some requests, and
/// <see cref="Stage" /> moves it from before the inner handler to after its response.
/// </remarks>
/// <param name="innerHandler">Answers released requests; this handler disposes it.</param>
/// <exception cref="ArgumentNullException">Thrown when <paramref name="innerHandler"/> is <see langword="null"/>.</exception>
public sealed class GatedHttpMessageHandler(HttpMessageHandler innerHandler)
    : DelegatingHandler(innerHandler ?? throw new ArgumentNullException(nameof(innerHandler)))
{
    private readonly HttpRequestJournal _journal = new();
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _pendingCount;
    private int _matchTaken;
    private Func<HttpRequestMessage, bool>? _match;

    /// <summary>Initializes a new instance of the <see cref="GatedHttpMessageHandler" /> class whose released requests get HTTP 200 with no content.</summary>
    [SuppressMessage(RuleCategories.Reliability, RuleIds.CA2000, Justification = "The delegating handler owns and disposes its inner handler.")]
    public GatedHttpMessageHandler()
        : this(new RecordingHttpMessageHandler())
    {
    }

    /// <summary>
    /// Gets or sets the predicate that selects the requests the gate holds, or <see langword="null" /> to hold every request.
    /// A request the predicate rejects is neither recorded nor held and goes straight to the inner handler. It runs on the
    /// sending thread, so it must not throw or block, and it may change while requests are in flight.
    /// </summary>
    public Func<HttpRequestMessage, bool>? Match
    {
        get => Volatile.Read(ref _match);
        set => Volatile.Write(ref _match, value);
    }

    /// <summary>
    /// Gets a value indicating whether the gate holds only the first request that <see cref="Match" /> accepts; later requests
    /// go straight to the inner handler.
    /// </summary>
    public bool OnlyFirstMatch { get; init; }

    /// <summary>Gets where in the exchange the gate holds a request; the default is <see cref="GatedHttpStage.BeforeSend" />.</summary>
    public GatedHttpStage Stage { get; init; }

    /// <summary>Gets a task that completes when the cancellation token of a held request fires.</summary>
    public Task Cancelled => _cancelled.Task;

    /// <summary>Gets a snapshot of the requests that arrived at the gate, held or released, in arrival order.</summary>
    public IReadOnlyList<CapturedHttpRequest> Requests => _journal.Requests;

    /// <summary>Gets the number of requests currently held at the gate.</summary>
    public int PendingCount => Volatile.Read(ref _pendingCount);

    /// <summary>Waits until at least <paramref name="count"/> requests have arrived at the gate.</summary>
    /// <param name="count">The number of requests to wait for.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The first <paramref name="count"/> arrived requests.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="count"/> is less than 1.</exception>
    public async Task<IReadOnlyList<CapturedHttpRequest>> WaitForRequests(int count, CancellationToken cancellationToken) =>
        await _journal.WaitFor(count, cancellationToken).ConfigureAwait(false);

    /// <summary>Opens the gate for held and later requests. Calling it again has no effect.</summary>
    public void Release() => _gate.TrySetResult();

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!IsGated(request))
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        // WHY: Count the request as held before recording it, so a completed wait observes it as pending.
        Interlocked.Increment(ref _pendingCount);
        try
        {
            await _journal.Record(request, cancellationToken).ConfigureAwait(false);
            if (Stage == GatedHttpStage.BeforeSend)
            {
                await WaitAtGate(cancellationToken).ConfigureAwait(false);
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }

            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            try
            {
                await WaitAtGate(cancellationToken).ConfigureAwait(false);
                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }
        finally
        {
            Interlocked.Decrement(ref _pendingCount);
        }
    }

    /// <inheritdoc />
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!IsGated(request))
        {
            return base.Send(request, cancellationToken);
        }

        // WHY: Count the request as held before recording it, so a completed wait observes it as pending.
        Interlocked.Increment(ref _pendingCount);
        try
        {
            _journal.RecordFromSend(request, cancellationToken);
            if (Stage == GatedHttpStage.BeforeSend)
            {
                WaitAtGate(cancellationToken).GetAwaiter().GetResult();
                return base.Send(request, cancellationToken);
            }

            var response = base.Send(request, cancellationToken);
            try
            {
                WaitAtGate(cancellationToken).GetAwaiter().GetResult();
                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }
        finally
        {
            Interlocked.Decrement(ref _pendingCount);
        }
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _gate.TrySetException(new ObjectDisposedException(nameof(GatedHttpMessageHandler)));
        }

        base.Dispose(disposing);
    }

    private bool IsGated(HttpRequestMessage request)
    {
        var match = Match;
        if (match is not null && !match(request))
        {
            return false;
        }

        return !OnlyFirstMatch || Interlocked.Exchange(ref _matchTaken, 1) == 0;
    }

    private async Task WaitAtGate(CancellationToken cancellationToken)
    {
        try
        {
            await _gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _cancelled.TrySetResult();
            throw;
        }
    }
}
