namespace SharedKernel.ChangeSignals;

/// <summary>What changed: a channel, and optionally the key of the one thing on it that changed.</summary>
/// <remarks>
/// A topic without a key stands for every key of its channel. A subscriber to it receives every change on the channel, and a
/// received change without a key reaches every subscriber of the channel, whatever key they subscribed to.
/// </remarks>
public sealed record ChangeTopic
{
    /// <summary>Creates a topic.</summary>
    /// <param name="channel">The channel, compared ordinally. The host configures the channels it serves.</param>
    /// <param name="key">The key of the changed thing, compared ordinally, or <see langword="null"/> for every key of the channel.</param>
    /// <exception cref="ArgumentException"><paramref name="channel"/> is blank, or <paramref name="key"/> is empty.</exception>
    public ChangeTopic(string channel, string? key = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        if (key is { Length: 0 })
        {
            throw new ArgumentException("A key is not empty. Pass null for every key of the channel.", nameof(key));
        }

        Channel = channel;
        Key = key;
    }

    /// <summary>Gets the channel.</summary>
    public string Channel { get; }

    /// <summary>Gets the key of the changed thing, or <see langword="null"/> for every key of the channel.</summary>
    public string? Key { get; }

    /// <summary>Returns whether a change of <paramref name="changed"/> concerns a subscriber of this topic.</summary>
    /// <param name="changed">The topic of a received change.</param>
    /// <returns><see langword="true"/> when the channels are equal and either side has no key or the keys are equal.</returns>
    internal bool Covers(ChangeTopic changed) => string.Equals(Channel, changed.Channel, StringComparison.Ordinal)
        && (Key is null || changed.Key is null || string.Equals(Key, changed.Key, StringComparison.Ordinal));
}
