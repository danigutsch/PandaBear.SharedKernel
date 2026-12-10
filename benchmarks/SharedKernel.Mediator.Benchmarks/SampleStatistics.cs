namespace SharedKernel.Mediator.Benchmarks;

/// <summary>Order statistics for small measurement samples.</summary>
internal static class SampleStatistics
{
    /// <summary>Returns the median, averaging the two middle values of an even count.</summary>
    /// <param name="values">The sample, in any order.</param>
    /// <exception cref="ArgumentException">The sample is empty.</exception>
    public static double Median(IEnumerable<double> values) => Quantile(Sorted(values), 0.5);

    /// <summary>Returns the middle value of an odd count, or the lower middle value of an even count.</summary>
    /// <param name="values">The sample, in any order.</param>
    /// <exception cref="ArgumentException">The sample is empty.</exception>
    public static long Median(IEnumerable<long> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? throw new ArgumentException("The sample is empty.", nameof(values)) : sorted[(sorted.Length - 1) / 2];
    }

    /// <summary>Returns the minimum, maximum and interquartile range.</summary>
    /// <param name="values">The sample, in any order.</param>
    /// <exception cref="ArgumentException">The sample is empty.</exception>
    public static RatioSpread Spread(IEnumerable<double> values)
    {
        var sorted = Sorted(values);
        return new RatioSpread(sorted[0], sorted[^1], Quantile(sorted, 0.75) - Quantile(sorted, 0.25));
    }

    /// <summary>Returns the treatment-to-control ratio of each pair whose control value is positive.</summary>
    /// <param name="treatment">The numerators, in pair order.</param>
    /// <param name="control">The denominators, in pair order.</param>
    /// <exception cref="ArgumentException">The two arms have different counts.</exception>
    public static double[] PairedRatios(IReadOnlyList<double> treatment, IReadOnlyList<double> control)
    {
        if (treatment.Count != control.Count)
        {
            throw new ArgumentException("Both arms need one value per pair.", nameof(control));
        }

        return [.. Enumerable.Range(0, control.Count).Where(pair => control[pair] > 0).Select(pair => treatment[pair] / control[pair])];
    }

    private static double[] Sorted(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? throw new ArgumentException("The sample is empty.", nameof(values)) : sorted;
    }

    private static double Quantile(double[] sorted, double fraction)
    {
        var rank = fraction * (sorted.Length - 1);
        var lower = (int)Math.Floor(rank);
        var upper = Math.Min(lower + 1, sorted.Length - 1);
        return sorted[lower] + ((sorted[upper] - sorted[lower]) * (rank - lower));
    }
}
