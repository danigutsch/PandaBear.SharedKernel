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
    /// Read it before a query and pass it to <see cref="ChangedSince"/> later, to learn whether the result of the query may
    /// be stale. The number counts the signals of every channel and key, so on a busy host it moves all the time: compare it
    /// directly only to learn whether anything at all was signaled. A position means something only in the process and
    /// to the instance that gave it. When several instances of a host serve one user, the code that reads the position and
    /// the code that checks it must run in the same instance, or skip the check and rely on signals and a periodic reload.
    /// </remarks>
    long Position { get; }

    /// <summary>Returns whether a signal that a subscription to some topics would have received was published after a position.</summary>
    /// <remarks>
    /// The matching rules are those of <see cref="Subscribe"/>: a change counts when its channel is the channel of a topic
    /// and either side has no key or the keys are equal, and a catch-up counts for every topic. Only a bounded number of the
    /// newest signals is remembered. When signals after <paramref name="position"/> are already forgotten, the answer is
    /// <see langword="true"/>, because one of them may have concerned the topics. A position that is not behind
    /// <see cref="Position"/> gives <see langword="false"/>.
    /// </remarks>
    /// <param name="position">A value read from <see cref="Position"/> of this instance earlier.</param>
    /// <param name="topics">The topics the caller reads, at least one.</param>
    /// <returns><see langword="true"/> when data of the topics may have changed since the position was read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="topics"/> or a topic is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="topics"/> is empty or names a channel the host did not configure.</exception>
    bool ChangedSince(long position, IReadOnlyCollection<ChangeTopic> topics);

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
