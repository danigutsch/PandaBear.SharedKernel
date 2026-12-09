using System.Globalization;

namespace SharedKernel.VictoriaMetrics;

/// <summary>Defines the admissible values and healthy threshold for one site observation.</summary>
public sealed class MetricHealthRule
{
    /// <summary>Creates a signal rule with a finite comparison threshold.</summary>
    /// <param name="domain">Admissible measurements.</param>
    /// <param name="comparison">Comparison for a healthy reading.</param>
    /// <param name="threshold">Finite value against which to compare.</param>
    /// <exception cref="ArgumentOutOfRangeException">The domain, comparison or threshold is unsupported.</exception>
    public MetricHealthRule(MetricDomain domain, MetricComparison comparison, double threshold)
    {
        if (!Enum.IsDefined(domain))
        {
            throw new ArgumentOutOfRangeException(nameof(domain));
        }

        if (!Enum.IsDefined(comparison))
        {
            throw new ArgumentOutOfRangeException(nameof(comparison));
        }

        if (!double.IsFinite(threshold))
        {
            throw new ArgumentOutOfRangeException(nameof(threshold));
        }

        Domain = domain;
        Comparison = comparison;
        Threshold = threshold;
    }

    /// <summary>Gets the admissible measurements.</summary>
    public MetricDomain Domain { get; }

    /// <summary>Gets the comparison that a healthy reading must satisfy.</summary>
    public MetricComparison Comparison { get; }

    /// <summary>Gets the finite threshold.</summary>
    public double Threshold { get; }

    /// <summary>Reads the domain, comparison and invariant threshold from a site declaration.</summary>
    /// <param name="domain">One of finite, nonnegative or binary.</param>
    /// <param name="comparison">One of equal, below or atLeast.</param>
    /// <param name="threshold">Finite comparison value in invariant notation.</param>
    /// <returns>A rule with the declared domain and comparison.</returns>
    /// <exception cref="FormatException">The declaration is unsupported or the threshold is not finite.</exception>
    public static MetricHealthRule Parse(string domain, string comparison, string threshold)
    {
        var values = domain switch
        {
            "finite" => MetricDomain.Finite,
            "nonnegative" => MetricDomain.Nonnegative,
            "binary" => MetricDomain.Binary,
            _ => throw new FormatException("Unknown health rule domain.")
        };
        var operation = comparison switch
        {
            "equal" => MetricComparison.Equal,
            "below" => MetricComparison.Below,
            "atLeast" => MetricComparison.AtLeast,
            _ => throw new FormatException("Unknown health threshold comparison.")
        };
        if (!double.TryParse(threshold, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number))
        {
            throw new FormatException("A health threshold must be a finite number.");
        }

        return new MetricHealthRule(values, operation, number);
    }

    /// <summary>Classifies a finite measurement after its source time has been checked.</summary>
    internal MetricStatus Evaluate(double value)
    {
        if ((Domain == MetricDomain.Nonnegative && value < 0) || (Domain == MetricDomain.Binary && value is not (0 or 1)))
        {
            return MetricStatus.Invalid;
        }

        var healthy = Comparison switch
        {
            MetricComparison.Below => value < Threshold,
            MetricComparison.AtLeast => value >= Threshold,
            _ => value == Threshold
        };
        return healthy ? MetricStatus.Healthy : MetricStatus.Unhealthy;
    }
}
