using SharedKernel.ChangeSignals;

namespace SharedKernel.Blazor.Tests;

/// <summary>
/// Change signals that count the subscriptions and the signals whose handler has finished, so that a test waits for a handler that runs on the
/// thread pool instead of sleeping.
/// </summary>
/// <param name="inner">The hub that does the work. Whoever created it disposes it.</param>
internal sealed class ObservedChangeSignals(ChangeSignalHub inner) : IChangeSignals
{
    private readonly Lock _gate = new();
    private readonly List<(int Count, TaskCompletionSource Reached)> _waiters = [];
    private readonly List<(int Count, TaskCompletionSource Reached)> _subscriptionWaiters = [];
    private int _subscriptions;
    private int _ended;
    private int _handled;

    /// <summary>Gets the number of subscriptions made so far.</summary>
    public int Subscriptions => Volatile.Read(ref _subscriptions);

    /// <summary>Gets the number of subscriptions that were ended.</summary>
    public int Ended => Volatile.Read(ref _ended);

    /// <summary>Gets the number of signals whose handler has finished.</summary>
    public int Handled => Volatile.Read(ref _handled);

    /// <summary>Gets the handler of the latest subscription, to call it after the subscription ended.</summary>
    public Func<ChangeSignal, CancellationToken, ValueTask>? LatestHandler { get; private set; }

    /// <summary>Gets the hub, to publish on it.</summary>
    public ChangeSignalHub Hub => inner;

    /// <inheritdoc />
    public long Position => inner.Position;

    /// <inheritdoc />
    public bool ChangedSince(long position, IReadOnlyCollection<ChangeTopic> topics) => inner.ChangedSince(position, topics);

    /// <summary>Waits until the handlers of the given number of signals have finished.</summary>
    /// <param name="count">The number of signals.</param>
    /// <returns>A task that completes when the handlers have finished.</returns>
    public Task WaitForHandled(int count)
    {
        lock (_gate)
        {
            if (_handled >= count)
            {
                return Task.CompletedTask;
            }

            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((count, reached));
            return reached.Task;
        }
    }

    /// <summary>Waits until the given number of subscriptions were made.</summary>
    /// <param name="count">The number of subscriptions.</param>
    /// <returns>A task that completes when the subscriptions were made.</returns>
    public Task WaitForSubscriptions(int count)
    {
        lock (_gate)
        {
            if (_subscriptions >= count)
            {
                return Task.CompletedTask;
            }

            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _subscriptionWaiters.Add((count, reached));
            return reached.Task;
        }
    }

    /// <inheritdoc />
    public IDisposable Subscribe(IReadOnlyCollection<ChangeTopic> topics, Func<ChangeSignal, CancellationToken, ValueTask> handler)
    {
        var subscription = inner.Subscribe(topics, Observe);
        LatestHandler = handler;
        MarkSubscribed();
        return new ObservedSubscription(subscription, () => Interlocked.Increment(ref _ended));

        async ValueTask Observe(ChangeSignal signal, CancellationToken cancellationToken)
        {
            try
            {
                await handler(signal, cancellationToken);
            }
            finally
            {
                MarkHandled();
            }
        }
    }

    private void MarkSubscribed()
    {
        TaskCompletionSource[] reached;
        lock (_gate)
        {
            _subscriptions++;
            reached = [.. _subscriptionWaiters.Where(waiter => waiter.Count <= _subscriptions).Select(waiter => waiter.Reached)];
            _subscriptionWaiters.RemoveAll(waiter => waiter.Count <= _subscriptions);
        }

        foreach (var waiter in reached)
        {
            waiter.SetResult();
        }
    }

    private void MarkHandled()
    {
        TaskCompletionSource[] reached;
        lock (_gate)
        {
            _handled++;
            reached = [.. _waiters.Where(waiter => waiter.Count <= _handled).Select(waiter => waiter.Reached)];
            _waiters.RemoveAll(waiter => waiter.Count <= _handled);
        }

        foreach (var waiter in reached)
        {
            waiter.SetResult();
        }
    }
}
