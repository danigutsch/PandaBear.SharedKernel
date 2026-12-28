using System.Security.Cryptography;

namespace SharedKernel.Scheduling;

/// <summary>
/// Calculates a capped exponential delay between attempts, optionally shortened by a random share (jitter).
/// </summary>
/// <remarks>
/// The delay doubles with every attempt: attempt zero waits the base delay, attempt one twice that, and so on, never
/// longer than the cap. The type only calculates the delay; the caller counts attempts and waits.
/// </remarks>
public static class Backoff
{
    private const int MaxShift = 63;

    /// <summary>
    /// Returns the base delay doubled once for each attempt and limited to the cap, without jitter. The result is exact.
    /// </summary>
    /// <param name="baseDelay">The delay of attempt zero.</param>
    /// <param name="maxDelay">The cap: the longest delay returned.</param>
    /// <param name="attempt">The zero-based attempt number, such as the count of earlier failures.</param>
    /// <returns><paramref name="baseDelay" /> times two to the power of <paramref name="attempt" />, at most <paramref name="maxDelay" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="baseDelay" /> is not greater than <see cref="TimeSpan.Zero" />, <paramref name="maxDelay" /> is less
    /// than <paramref name="baseDelay" />, or <paramref name="attempt" /> is negative.
    /// </exception>
    public static TimeSpan Delay(TimeSpan baseDelay, TimeSpan maxDelay, int attempt)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(baseDelay, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDelay, baseDelay);
        ArgumentOutOfRangeException.ThrowIfNegative(attempt);

        // WHY: Comparing against the shifted cap, instead of shifting the base first, cannot overflow for any attempt.
        return attempt < MaxShift && baseDelay.Ticks <= maxDelay.Ticks >> attempt
            ? TimeSpan.FromTicks(baseDelay.Ticks << attempt)
            : maxDelay;
    }

    /// <summary>
    /// Returns the capped exponential delay shortened by a random share of at most <paramref name="jitter" />, drawn from the
    /// system's random number generator, so that callers that fail together do not retry together.
    /// </summary>
    /// <param name="baseDelay">The delay of attempt zero before jitter.</param>
    /// <param name="maxDelay">The cap: the longest delay returned.</param>
    /// <param name="attempt">The zero-based attempt number, such as the count of earlier failures.</param>
    /// <param name="jitter">
    /// The largest share of the delay that the random value removes, from zero (none, the exact delay) to one (the result lies
    /// anywhere between zero and the exact delay).
    /// </param>
    /// <returns>A delay between the exact delay times one minus <paramref name="jitter" /> and the exact delay.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="baseDelay" /> is not greater than <see cref="TimeSpan.Zero" />, <paramref name="maxDelay" /> is less
    /// than <paramref name="baseDelay" />, <paramref name="attempt" /> is negative, or <paramref name="jitter" /> is not between zero and one.
    /// </exception>
    public static TimeSpan Delay(TimeSpan baseDelay, TimeSpan maxDelay, int attempt, double jitter) =>
        Delay(baseDelay, maxDelay, attempt, jitter, NextSystemRandom);

    /// <summary>
    /// Returns the capped exponential delay shortened by a random share of at most <paramref name="jitter" />, drawn from
    /// <paramref name="random" />, so that a test or a caller with its own generator controls the result.
    /// </summary>
    /// <param name="baseDelay">The delay of attempt zero before jitter.</param>
    /// <param name="maxDelay">The cap: the longest delay returned.</param>
    /// <param name="attempt">The zero-based attempt number, such as the count of earlier failures.</param>
    /// <param name="jitter">
    /// The largest share of the delay that the random value removes, from zero (none, the exact delay) to one (the result lies
    /// anywhere between zero and the exact delay).
    /// </param>
    /// <param name="random">
    /// Returns the next random value between zero and one, such as <see cref="Random.NextDouble()" />. It is called once. A value
    /// outside that range counts as the nearest bound, and a value that is not a number as zero.
    /// </param>
    /// <returns>The exact delay shortened by its share of <paramref name="jitter" /> times the random value.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="random" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="baseDelay" /> is not greater than <see cref="TimeSpan.Zero" />, <paramref name="maxDelay" /> is less
    /// than <paramref name="baseDelay" />, <paramref name="attempt" /> is negative, or <paramref name="jitter" /> is not between zero and one.
    /// </exception>
    public static TimeSpan Delay(TimeSpan baseDelay, TimeSpan maxDelay, int attempt, double jitter, Func<double> random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (jitter is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(jitter), jitter, "Jitter must be between zero and one.");
        }

        var exact = Delay(baseDelay, maxDelay, attempt);
        var value = random();
        var share = jitter * (double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1));

        return exact - TimeSpan.FromTicks((long)(exact.Ticks * share));
    }

    private static double NextSystemRandom() => RandomNumberGenerator.GetInt32(int.MaxValue) / (double)int.MaxValue;
}
