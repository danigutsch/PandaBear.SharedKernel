using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.ChangeSignals;

/// <summary>What a subscriber receives: a change of one topic, or a catch-up.</summary>
/// <remarks>
/// A catch-up means that notices may have been missed, so the subscriber loads everything again. A subscriber receives one
/// when the source reconnected and when its own queue overflowed.
/// </remarks>
public sealed record ChangeSignal
{
    private ChangeSignal(ChangeTopic? topic) => Topic = topic;

    /// <summary>Gets the catch-up signal.</summary>
    public static ChangeSignal CatchUp { get; } = new((ChangeTopic?)null);

    /// <summary>Gets the topic that changed, or <see langword="null"/> for a catch-up. Its key is <see langword="null"/> when everything on the channel may have changed.</summary>
    public ChangeTopic? Topic { get; }

    /// <summary>Gets whether notices may have been missed, so that everything must be loaded again.</summary>
    [MemberNotNullWhen(false, nameof(Topic))]
    public bool IsCatchUp => Topic is null;

    /// <summary>Creates the signal of a change.</summary>
    /// <param name="topic">The topic that changed.</param>
    /// <returns>The signal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="topic"/> is <see langword="null"/>.</exception>
    public static ChangeSignal Changed(ChangeTopic topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return new ChangeSignal(topic);
    }
}
