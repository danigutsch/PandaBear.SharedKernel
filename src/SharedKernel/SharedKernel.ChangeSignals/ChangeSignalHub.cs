using System.Collections.Frozen;
using Microsoft.Extensions.Logging;

namespace SharedKernel.ChangeSignals;

/// <summary>Delivers the signals it is given to the subscribers of one process.</summary>
/// <remarks>
/// <para>
/// The hub is the in-memory implementation of <see cref="IChangeSignals"/> and the building block of a provider package: a
/// listener of a database or a broker calls <see cref="Publish"/> for each notice it receives and <see cref="PublishCatchUp"/>
/// whenever it may have missed some, such as after it connected. A single-process host and a test publish to it directly.
/// </para>
/// <para>All members are safe to call from several threads. <see cref="Publish"/> and <see cref="PublishCatchUp"/> never wait for a handler.</para>
/// </remarks>
public sealed class ChangeSignalHub : IChangeSignals, IDisposable, IAsyncDisposable
{
    /// <summary>How many signals wait for the handler of one subscriber before they become one catch-up, unless the host sets another number.</summary>
    public const int DefaultSubscriberQueueCapacity = 64;

    /// <summary>How many signals the hub remembers for <see cref="ChangedSince"/>, unless the host sets another number.</summary>
    public const int DefaultSignalHistoryCapacity = 1024;

    private readonly FrozenSet<string> channels;
    private readonly ChangeTopic?[] history;
    private readonly ILogger<ChangeSignalHub> logger;
    private readonly int subscriberQueueCapacity;
    private readonly Lock gate = new();
    private ChangeSubscription[] subscriptions = [];
    private Task[] unsubscribing = [];
    private long position;
    private bool disposed;

    /// <summary>Creates a hub for the channels of the host.</summary>
    /// <param name="channels">The channels the host serves, compared ordinally; at least one.</param>
    /// <param name="logger">Receives the failures of handlers.</param>
    /// <param name="subscriberQueueCapacity">How many signals wait for the handler of one subscriber before they become one catch-up.</param>
    /// <exception cref="ArgumentNullException"><paramref name="channels"/> or <paramref name="logger"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="channels"/> is empty or holds a blank channel.</exception>
    /// <param name="signalHistoryCapacity">How many of the newest signals the hub remembers for <see cref="ChangedSince"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="subscriberQueueCapacity"/> or <paramref name="signalHistoryCapacity"/> is less than one.</exception>
    public ChangeSignalHub(
        IEnumerable<string> channels,
        ILogger<ChangeSignalHub> logger,
        int subscriberQueueCapacity = DefaultSubscriberQueueCapacity,
        int signalHistoryCapacity = DefaultSignalHistoryCapacity)
    {
        ArgumentNullException.ThrowIfNull(logger);

        this.channels = Checked(channels, subscriberQueueCapacity, signalHistoryCapacity);
        history = new ChangeTopic?[signalHistoryCapacity];
        this.logger = logger;
        this.subscriberQueueCapacity = subscriberQueueCapacity;
    }

    /// <summary>Gets the channels the host serves.</summary>
    public IReadOnlyCollection<string> Channels => channels;

    /// <inheritdoc />
    public long Position => Interlocked.Read(ref position);

    /// <summary>Gets how many subscriptions the hub holds.</summary>
    internal int SubscriptionCount => Volatile.Read(ref subscriptions).Length;

    /// <inheritdoc />
    /// <remarks>
    /// The hub remembers the topics of its newest signals, <see cref="DefaultSignalHistoryCapacity"/> unless the host set
    /// another number. A disposed hub still answers for the signals it received.
    /// </remarks>
    public bool ChangedSince(long position, IReadOnlyCollection<ChangeTopic> topics)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        var read = CheckedTopics(topics);

        lock (gate)
        {
            if (this.position - position > history.Length)
            {
                return true;
            }

            for (var later = position + 1; later <= this.position; later++)
            {
                if (Concerns(read, history[(later - 1) % history.Length]))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <inheritdoc />
    public IDisposable Subscribe(IReadOnlyCollection<ChangeTopic> topics, Func<ChangeSignal, CancellationToken, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var subscribed = CheckedTopics(topics);

        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            var subscription = new ChangeSubscription(subscribed, handler, subscriberQueueCapacity, logger, Remove);
            subscriptions = [.. subscriptions, subscription];
            return subscription;
        }
    }

    /// <summary>Signals a change to the subscribers it concerns.</summary>
    /// <remarks>
    /// A change with a key reaches the subscribers of that key and the subscribers of the whole channel. A change without a
    /// key means that everything on the channel may have changed and reaches every subscriber of the channel. A disposed hub
    /// ignores the call, so a listener that is still stopping does not fail.
    /// </remarks>
    /// <param name="topic">What changed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="topic"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The channel of <paramref name="topic"/> is not one of <see cref="Channels"/>.</exception>
    public void Publish(ChangeTopic topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (!channels.Contains(topic.Channel))
        {
            throw new ArgumentException($"The channel '{topic.Channel}' is not configured for change signals.", nameof(topic));
        }

        Receive(ChangeSignal.Changed(topic));
    }

    /// <summary>Tells every subscriber that notices may have been missed, so that each loads everything again.</summary>
    /// <remarks>A disposed hub ignores the call.</remarks>
    public void PublishCatchUp() => Receive(ChangeSignal.CatchUp);

    /// <summary>Ends every subscription and cancels the running handlers without waiting for them.</summary>
    public void Dispose() => _ = End();

    /// <summary>Ends every subscription, cancels the running handlers and waits until each has returned, also the handler of a subscriber that just unsubscribed.</summary>
    /// <remarks>Signals that still wait in a queue are dropped. Do not await this from inside a handler: it would wait for itself.</remarks>
    /// <returns>A task that completes when no handler runs any more.</returns>
    public async ValueTask DisposeAsync()
        => await Task.WhenAll(End()).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    /// <summary>Checks the channels and the capacities of a hub.</summary>
    /// <param name="channels">The channels the host serves.</param>
    /// <param name="subscriberQueueCapacity">The queue capacity of each subscriber.</param>
    /// <param name="signalHistoryCapacity">How many signals the hub remembers.</param>
    /// <returns>The distinct channels.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="channels"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="channels"/> is empty or holds a blank channel.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="subscriberQueueCapacity"/> or <paramref name="signalHistoryCapacity"/> is less than one.</exception>
    internal static FrozenSet<string> Checked(IEnumerable<string> channels, int subscriberQueueCapacity, int signalHistoryCapacity)
    {
        ArgumentNullException.ThrowIfNull(channels);
        ArgumentOutOfRangeException.ThrowIfLessThan(subscriberQueueCapacity, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(signalHistoryCapacity, 1);

        var set = channels.ToFrozenSet(StringComparer.Ordinal);
        if (set.Count == 0)
        {
            throw new ArgumentException("At least one channel is required.", nameof(channels));
        }

        if (set.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A channel is not blank.", nameof(channels));
        }

        return set;
    }

    private static bool Concerns(ChangeTopic[] read, ChangeTopic? changed)
    {
        if (changed is null)
        {
            return true;
        }

        foreach (var topic in read)
        {
            if (topic.Covers(changed))
            {
                return true;
            }
        }

        return false;
    }

    private ChangeTopic[] CheckedTopics(IReadOnlyCollection<ChangeTopic> topics)
    {
        ArgumentNullException.ThrowIfNull(topics);

        ChangeTopic[] checkedTopics = [.. topics];
        if (checkedTopics.Length == 0)
        {
            throw new ArgumentException("At least one topic is required.", nameof(topics));
        }

        foreach (var topic in checkedTopics)
        {
            ArgumentNullException.ThrowIfNull(topic, nameof(topics));
            if (!channels.Contains(topic.Channel))
            {
                throw new ArgumentException($"The channel '{topic.Channel}' is not configured for change signals.", nameof(topics));
            }
        }

        return checkedTopics;
    }

    private void Receive(ChangeSignal signal)
    {
        ChangeSubscription[] current;
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            history[position % history.Length] = signal.Topic;
            position++;
            current = subscriptions;
        }

        foreach (var subscription in current)
        {
            subscription.Offer(signal);
        }
    }

    private void Remove(ChangeSubscription subscription)
    {
        lock (gate)
        {
            subscriptions = [.. subscriptions.Where(current => !ReferenceEquals(current, subscription))];
            unsubscribing = [.. unsubscribing.Where(static delivery => !delivery.IsCompleted), subscription.Completion];
        }
    }

    private Task[] End()
    {
        ChangeSubscription[] ending;
        Task[] alreadyUnsubscribing;
        lock (gate)
        {
            disposed = true;
            ending = subscriptions;
            alreadyUnsubscribing = unsubscribing;
        }

        foreach (var subscription in ending)
        {
            subscription.Dispose();
        }

        return [.. alreadyUnsubscribing, .. ending.Select(static subscription => subscription.Completion)];
    }
}
