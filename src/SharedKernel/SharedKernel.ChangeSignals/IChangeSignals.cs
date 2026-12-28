namespace SharedKernel.ChangeSignals;

/// <summary>Tells subscribers that data changed, so they can load it again instead of polling.</summary>
/// <remarks>
/// A signal carries no data, only what changed. Signals are hints: a subscriber that must never miss a change also loads its
/// data when it starts and on every catch-up, and compares <see cref="Position"/> around its own queries.
/// </remarks>
public interface IChangeSignals
{
    /// <summary>Gets a number that grows with every signal received, whether or not anyone subscribed to it.</summary>
    /// <remarks>
    /// Read it before a query and compare it later: a different value means that something was signaled since, so the result
    /// of the query may be stale.
    /// </remarks>
    long Position { get; }

    /// <summary>Subscribes a handler to the changes of some topics and to every catch-up.</summary>
    /// <remarks>
    /// The handler runs on the thread pool, never on the publisher's thread, one signal at a time and in the order received.
    /// Each subscription has its own bounded queue; when it overflows, the queued and the overflowing signals become one
    /// catch-up. A handler that throws is logged and receives the next signal. The token passed to the handler is cancelled
    /// when the subscription ends. Disposing the result does not wait for a handler that is running.
    /// </remarks>
    /// <param name="topics">The topics, at least one. A topic without a key receives every change on its channel.</param>
    /// <param name="handler">Receives each signal and the token of the subscription.</param>
    /// <returns>The subscription; disposing it unsubscribes, also from inside the handler.</returns>
    /// <exception cref="ArgumentNullException">An argument or a topic is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="topics"/> is empty or names a channel the host did not configure.</exception>
    /// <exception cref="ObjectDisposedException">The host is shutting down.</exception>
    IDisposable Subscribe(IReadOnlyCollection<ChangeTopic> topics, Func<ChangeSignal, CancellationToken, ValueTask> handler);
}
