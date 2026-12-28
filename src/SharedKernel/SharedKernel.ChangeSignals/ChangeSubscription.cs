using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace SharedKernel.ChangeSignals;

/// <summary>One subscriber of a <see cref="ChangeSignalHub"/>: its topics, its bounded queue and the task that runs its handler.</summary>
internal sealed class ChangeSubscription : IDisposable
{
    private readonly ChangeTopic[] topics;
    private readonly Func<ChangeSignal, CancellationToken, ValueTask> handler;
    private readonly ILogger logger;
    private readonly Action<ChangeSubscription> unsubscribe;
    private readonly Channel<ChangeSignal> queue;
    private readonly CancellationTokenSource ending = new();
    private readonly CancellationToken endingToken;
    private readonly Lock gate = new();
    private bool overflowed;
    private int ended;

    /// <summary>Creates the subscription and starts delivering.</summary>
    /// <param name="topics">The subscribed topics.</param>
    /// <param name="handler">The handler of the subscriber.</param>
    /// <param name="queueCapacity">How many signals may wait for the handler.</param>
    /// <param name="logger">Receives the failures of the handler.</param>
    /// <param name="unsubscribe">Removes the subscription from its hub.</param>
    public ChangeSubscription(
        ChangeTopic[] topics,
        Func<ChangeSignal, CancellationToken, ValueTask> handler,
        int queueCapacity,
        ILogger logger,
        Action<ChangeSubscription> unsubscribe)
    {
        this.topics = topics;
        this.handler = handler;
        this.logger = logger;
        this.unsubscribe = unsubscribe;
        queue = Channel.CreateBounded<ChangeSignal>(new BoundedChannelOptions(queueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
        });
        endingToken = ending.Token;
        Completion = Task.Run(Deliver);
    }

    /// <summary>Gets the task that ends when the subscription ended and its handler returned.</summary>
    public Task Completion { get; }

    /// <summary>Queues a signal for the handler when it concerns this subscriber.</summary>
    /// <param name="signal">A received signal.</param>
    public void Offer(ChangeSignal signal)
    {
        if (!signal.IsCatchUp && !Array.Exists(topics, topic => topic.Covers(signal.Topic)))
        {
            return;
        }

        lock (gate)
        {
            // WHY: while an overflow is pending, its catch-up also stands for this signal, so the signal is not queued.
            overflowed = overflowed || !queue.Writer.TryWrite(signal);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref ended, 1) != 0)
        {
            return;
        }

        unsubscribe(this);
        ending.Cancel();
        ending.Dispose();
        _ = queue.Writer.TryComplete();
    }

    private static bool CanReport(Exception exception) => exception is not OutOfMemoryException
        and not StackOverflowException and not ThreadAbortException;

    private async Task Deliver()
    {
        while (await queue.Reader.WaitToReadAsync(CancellationToken.None).ConfigureAwait(false))
        {
            while (queue.Reader.TryRead(out var signal))
            {
                if (Volatile.Read(ref ended) == 0)
                {
                    await Handle(Collapsed(signal)).ConfigureAwait(false);
                }
            }
        }
    }

    private ChangeSignal Collapsed(ChangeSignal signal)
    {
        lock (gate)
        {
            if (!overflowed)
            {
                return signal;
            }

            while (queue.Reader.TryRead(out _))
            {
            }

            overflowed = false;
            return ChangeSignal.CatchUp;
        }
    }

    private async ValueTask Handle(ChangeSignal signal)
    {
        try
        {
            await handler(signal, endingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (endingToken.IsCancellationRequested)
        {
            // WHY: the handler stopped because its subscription ended, which is not a failure.
        }
        catch (Exception exception) when (CanReport(exception))
        {
            var errorType = exception.GetType();
            ChangeSignalLog.HandlerFailed(logger, exception, errorType.FullName ?? errorType.Name);
        }
    }
}
