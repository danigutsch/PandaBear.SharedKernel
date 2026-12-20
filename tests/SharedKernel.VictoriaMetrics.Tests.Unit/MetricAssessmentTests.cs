namespace SharedKernel.VictoriaMetrics.Tests.Unit;

/// <summary>Exercises the boundaries that decide whether a native observation is fit to report.</summary>
public sealed class MetricAssessmentTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeMilliseconds(100_250);

    [Theory]
    [InlineData("nonnegative", "below", "1.25e1", MetricDomain.Nonnegative, MetricComparison.Below, 12.5)]
    [InlineData("binary", "equal", "1", MetricDomain.Binary, MetricComparison.Equal, 1)]
    [InlineData("finite", "atLeast", "-2", MetricDomain.Finite, MetricComparison.AtLeast, -2)]
    public void Reads_the_site_operators_in_invariant_notation(string domain, string comparison, string threshold,
        MetricDomain values, MetricComparison operation, double limit)
    {
        // Act
        var rule = MetricHealthRule.Parse(domain, comparison, threshold);

        // Assert
        rule.Domain.ShouldBe(values);
        rule.Comparison.ShouldBe(operation);
        rule.Threshold.ShouldBe(limit);
    }

    [Theory]
    [InlineData("unknown", "equal", "0")]
    [InlineData("binary", "above", "0")]
    [InlineData("finite", "equal", "NaN")]
    [InlineData("finite", "equal", "1,25")]
    public void Refuses_ambiguous_or_nonfinite_site_rules(string domain, string comparison, string threshold)
    {
        // Act
        Action read = () => _ = MetricHealthRule.Parse(domain, comparison, threshold);

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData(MetricDomain.Nonnegative, MetricComparison.Below, 12, 12, 100, MetricStatus.Unhealthy)]
    [InlineData(MetricDomain.Nonnegative, MetricComparison.Below, 12, 11.99, 55.25, MetricStatus.Healthy)]
    [InlineData(MetricDomain.Nonnegative, MetricComparison.Below, 12, 0, 55.249, MetricStatus.Unknown)]
    [InlineData(MetricDomain.Nonnegative, MetricComparison.Below, 12, 0, 102.251, MetricStatus.Unknown)]
    [InlineData(MetricDomain.Nonnegative, MetricComparison.Below, 12, -1, 100, MetricStatus.Invalid)]
    [InlineData(MetricDomain.Finite, MetricComparison.AtLeast, -2, -2, 102.25, MetricStatus.Healthy)]
    [InlineData(MetricDomain.Finite, MetricComparison.AtLeast, -2, -2.01, 100, MetricStatus.Unhealthy)]
    [InlineData(MetricDomain.Binary, MetricComparison.Equal, 1, 1, 100, MetricStatus.Healthy)]
    [InlineData(MetricDomain.Binary, MetricComparison.Equal, 1, 0, 100, MetricStatus.Unhealthy)]
    [InlineData(MetricDomain.Binary, MetricComparison.Equal, 1, 2, 100, MetricStatus.Invalid)]
    [InlineData(MetricDomain.Binary, MetricComparison.Equal, 1, double.NaN, 100, MetricStatus.Unknown)]
    [InlineData(MetricDomain.Binary, MetricComparison.Equal, 1, 1, double.NegativeInfinity, MetricStatus.Unknown)]
    public void Assesses_the_source_clock_domain_and_site_limit(MetricDomain domain, MetricComparison comparison,
        double threshold, double value, double timestamp, MetricStatus expected)
    {
        // Arrange
        var rule = new MetricHealthRule(domain, comparison, threshold);
        var rules = new Dictionary<string, MetricHealthRule>(StringComparer.Ordinal) { ["ready"] = rule };
        var policy = new MetricAssessmentPolicy(45, 2, rules);
        rules.Clear();
        var samples = new Dictionary<string, MetricSample?>(StringComparer.Ordinal) { ["ready"] = new(value, timestamp) };

        // Act
        var result = policy.Evaluate(samples, Now);

        // Assert
        result.Signals["ready"].ShouldBe(expected);
        result.Status.ShouldBe(expected == MetricStatus.Invalid ? MetricStatus.Unknown : expected);
        policy.Signals["ready"].Domain.ShouldBe(domain);
        policy.Signals["ready"].Comparison.ShouldBe(comparison);
        policy.Signals["ready"].Threshold.ShouldBe(threshold);
        policy.MaxAgeSeconds.ShouldBe(45);
        policy.FutureToleranceSeconds.ShouldBe(2);
    }

    [Fact]
    public void Requires_every_selected_signal_before_returning_a_known_health_state()
    {
        // Arrange
        var rule = new MetricHealthRule(MetricDomain.Binary, MetricComparison.Equal, 1);
        var rules = new Dictionary<string, MetricHealthRule>(StringComparer.Ordinal) { ["alpha"] = rule, ["beta"] = rule };
        var policy = new MetricAssessmentPolicy(0, 0, rules);
        var samples = new Dictionary<string, MetricSample?>(StringComparer.Ordinal) { ["alpha"] = new(0, 100.25), ["spare"] = null };

        // Act
        var partial = policy.Evaluate(samples, Now);

        // Assert
        partial.Signals.Count.ShouldBe(2);
        partial.Signals["beta"].ShouldBe(MetricStatus.Unknown);
        partial.Signals["alpha"].ShouldBe(MetricStatus.Unhealthy);
        partial.Status.ShouldBe(MetricStatus.Unknown);
        samples["beta"] = new(1, 100.25);
        policy.Evaluate(samples, Now).Status.ShouldBe(MetricStatus.Unhealthy);
        samples["alpha"] = new(1, 100.25);
        policy.Evaluate(samples, Now).Status.ShouldBe(MetricStatus.Healthy);
    }

    [Theory]
    [InlineData((MetricDomain)9, MetricComparison.Equal, 0)]
    [InlineData(MetricDomain.Binary, (MetricComparison)9, 0)]
    [InlineData(MetricDomain.Binary, MetricComparison.Equal, double.PositiveInfinity)]
    public void Rejects_unsupported_predicates(MetricDomain domain, MetricComparison comparison, double threshold)
    {
        // Act
        Action create = () => _ = new MetricHealthRule(domain, comparison, threshold);

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(-1, 0, 1, "x")]
    [InlineData(0, -1, 1, "x")]
    [InlineData(0, 0, 0, "x")]
    [InlineData(0, 0, 129, "x")]
    [InlineData(0, 0, 1, "-")]
    public void Rejects_ambiguous_names_empty_policies_and_negative_durations(int age, int tolerance, int count, string prefix)
    {
        // Arrange
        var rule = new MetricHealthRule(MetricDomain.Finite, MetricComparison.Below, 2);
        var rules = Enumerable.Range(0, count).ToDictionary(index => prefix + index, _ => rule, StringComparer.Ordinal);

        // Act
        var exception = Record.Exception(() => new MetricAssessmentPolicy(age, tolerance, rules));

        // Assert
        exception.ShouldBeAssignableTo<ArgumentException>();
    }
}
