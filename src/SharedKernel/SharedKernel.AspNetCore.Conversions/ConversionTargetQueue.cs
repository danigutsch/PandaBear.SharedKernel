using System.Threading.Channels;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// The bounded queue between the requests that report conversions and one target. Adding never waits: a full queue, or one closed
/// because the host is stopping, drops the event and counts it for this target.
/// </summary>
internal sealed class ConversionTargetQueue
{
    private readonly Channel<ConversionDelivery> _channel;
    private readonly ConversionMetrics _metrics;
    private volatile bool _closed;
    private int _abandoned;

    /// <summary>Initializes the queue of <paramref name="target"/>.</summary>
    /// <param name="target">The target that the queued events are sent to.</param>
    /// <param name="capacity">How many events wait at most.</param>
    /// <param name="metrics">The counter of dropped events.</param>
    public ConversionTargetQueue(IConversionTarget target, int capacity, ConversionMetrics metrics)
    {
        Target = target;
        Name = target.Name;
        _metrics = metrics;
        _channel = Channel.CreateBounded<ConversionDelivery>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
        });
    }

    /// <summary>Gets the target.</summary>
    public IConversionTarget Target { get; }

    /// <summary>Gets the name of the target, read once.</summary>
    public string Name { get; }

    /// <summary>Gets the reader the dispatcher takes events from.</summary>
    public ChannelReader<ConversionDelivery> Reader => _channel.Reader;

    /// <summary>Adds an event without waiting, or drops and counts it.</summary>
    /// <param name="delivery">The event.</param>
    public void Enqueue(ConversionDelivery delivery)
    {
        if (!_channel.Writer.TryWrite(delivery))
        {
            _metrics.Dropped(Name, _closed ? ConversionTelemetry.ShutdownReason : ConversionTelemetry.QueueFullReason);
        }
    }

    /// <summary>Closes the queue: what is queued can still be read, and anything added from now on is dropped.</summary>
    public void Close()
    {
        _closed = true;
        _channel.Writer.TryComplete();
    }

    /// <summary>Notes events that were in flight when sending was given up.</summary>
    /// <param name="count">How many.</param>
    public void Abandon(int count) => Interlocked.Add(ref _abandoned, count);

    /// <summary>Removes what is still queued without sending it and adds the abandoned events.</summary>
    /// <returns>How many events were not sent.</returns>
    public int TakeUnsent()
    {
        var count = Interlocked.Exchange(ref _abandoned, 0);
        while (_channel.Reader.TryRead(out _))
        {
            count++;
        }

        return count;
    }
}
