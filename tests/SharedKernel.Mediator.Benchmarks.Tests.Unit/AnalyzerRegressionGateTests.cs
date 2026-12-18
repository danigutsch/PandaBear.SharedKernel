namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>Tests the decisions of the analyzer regression gate: comparability, per-suite verdicts and the timing-only retry.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.RegressionGateCapability)]
public sealed class AnalyzerRegressionGateTests
{
    [Fact]
    public void Measurement_within_every_limit_passes()
    {
        // Arrange
        var expected = Baselines.Measurement(ratio: 1.2);
        var actual = Baselines.Measurement(ratio: 1.2 * AnalyzerRegressionGate.MaximumCompilerOverheadRatio,
            allocatedBytes: (long)(1_000 * AnalyzerRegressionGate.MaximumAllocationRatio));

        // Act
        var verdict = AnalyzerRegressionGate.Evaluate(Baselines.Collection(expected), expected, actual);

        // Assert
        verdict.ShouldBe(new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Passed, string.Empty));
    }

    [Fact]
    public void Gated_ratio_above_the_overhead_limit_is_a_timing_breach()
    {
        // Arrange
        var expected = Baselines.Measurement(ratio: 1.2);
        var actual = Baselines.Measurement(ratio: 1.81);

        // Act
        var verdict = AnalyzerRegressionGate.Evaluate(Baselines.Collection(expected), expected, actual);

        // Assert
        verdict.Outcome.ShouldBe(AnalyzerSuiteOutcome.TimingExceeded);
        verdict.Reason.ShouldBe("PairedCpuRatio 1.810 exceeds 1.800");
    }

    [Fact]
    public void Missing_measured_ratio_is_a_timing_breach()
    {
        // Arrange
        var expected = Baselines.Measurement();
        var actual = Baselines.Measurement() with
        {
            CompilerComparison = Baselines.Measurement().CompilerComparison with { MedianPairedCpuRatio = null },
        };

        // Act
        var verdict = AnalyzerRegressionGate.Evaluate(Baselines.Collection(expected), expected, actual);

        // Assert
        verdict.Outcome.ShouldBe(AnalyzerSuiteOutcome.TimingExceeded);
        verdict.Reason.ShouldContain("missing", StringComparison.Ordinal);
    }

    [Fact]
    public void Allocation_above_its_limit_fails_without_a_retry()
    {
        // Arrange
        var expected = Baselines.Measurement(allocatedBytes: 1_000);
        var actual = Baselines.Measurement(allocatedBytes: 1_201);

        // Act
        var verdict = AnalyzerRegressionGate.Evaluate(Baselines.Collection(expected), expected, actual);

        // Assert
        verdict.ShouldBe(new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Failed, "allocated bytes 1201 exceed 1200"));
    }

    [Fact]
    public void Different_diagnostic_count_fails_before_any_cost_is_compared()
    {
        // Arrange
        var expected = Baselines.Measurement(diagnostics: 10);
        var actual = Baselines.Measurement(diagnostics: 9, ratio: 9);

        // Act
        var verdict = AnalyzerRegressionGate.Evaluate(Baselines.Collection(expected), expected, actual);

        // Assert
        verdict.ShouldBe(new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Failed, "diagnostic count 9 differs from the baseline count 10"));
    }

    [Theory]
    [InlineData(0L, 1.2)]
    [InlineData(1_000L, 0.0)]
    [InlineData(1_000L, double.NaN)]
    public void Baseline_entry_without_usable_allocation_or_ratio_fails(long allocatedBytes, double ratio)
    {
        // Arrange
        var expected = Baselines.Measurement(ratio: ratio, allocatedBytes: allocatedBytes);
        var actual = Baselines.Measurement();

        // Act
        var verdict = AnalyzerRegressionGate.Evaluate(Baselines.Collection(expected), expected, actual);

        // Assert
        verdict.ShouldBe(new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Failed, "the baseline entry has no usable allocation or PairedCpuRatio value"));
    }

    [Theory]
    [InlineData(nameof(AnalyzerSuiteOutcome.Passed), null, false)]
    [InlineData(nameof(AnalyzerSuiteOutcome.TimingExceeded), nameof(AnalyzerSuiteOutcome.Passed), false)]
    [InlineData(nameof(AnalyzerSuiteOutcome.TimingExceeded), nameof(AnalyzerSuiteOutcome.TimingExceeded), true)]
    [InlineData(nameof(AnalyzerSuiteOutcome.TimingExceeded), nameof(AnalyzerSuiteOutcome.Failed), true)]
    [InlineData(nameof(AnalyzerSuiteOutcome.TimingExceeded), null, true)]
    [InlineData(nameof(AnalyzerSuiteOutcome.Failed), nameof(AnalyzerSuiteOutcome.Passed), true)]
    [InlineData(nameof(AnalyzerSuiteOutcome.Failed), null, true)]
    public void Only_a_timing_breach_can_be_cleared_by_a_passing_retry(string first, string? retry, bool fails)
    {
        // Arrange
        var firstOutcome = Enum.Parse<AnalyzerSuiteOutcome>(first);
        AnalyzerSuiteOutcome? retryOutcome = retry is null ? null : Enum.Parse<AnalyzerSuiteOutcome>(retry);

        // Act
        var result = AnalyzerRegressionGate.Fails(firstOutcome, retryOutcome);

        // Assert
        result.ShouldBe(fails);
    }

    [Fact]
    public void Baselines_with_the_same_settings_are_comparable_whatever_their_measurements()
    {
        // Arrange
        var recorded = Baselines.Collection(Baselines.Measurement());
        var current = Baselines.Collection();

        // Act
        var comparable = AnalyzerRegressionGate.IsComparable(recorded, current);

        // Assert
        comparable.ShouldBeTrue();
    }

    [Theory]
    [InlineData("schema")]
    [InlineData("runtime")]
    [InlineData("operating system")]
    [InlineData("architecture")]
    [InlineData("tiering")]
    [InlineData("compatibility tiering")]
    [InlineData("source counts")]
    [InlineData("samples")]
    [InlineData("iterations")]
    [InlineData("pairs")]
    [InlineData("gate metric")]
    [InlineData("overhead limit")]
    [InlineData("allocation limit")]
    public void Baselines_that_differ_in_a_measurement_setting_are_not_comparable(string setting)
    {
        // Arrange
        var recorded = Baselines.Collection(Baselines.Measurement());
        var current = Baselines.WithChangedSetting(Baselines.Collection(), setting);

        // Act
        var comparable = AnalyzerRegressionGate.IsComparable(recorded, current);

        // Assert
        comparable.ShouldBeFalse(setting);
    }

    [Theory]
    [InlineData(".NET 11.0.0", ".NET 11.0.1", true)]
    [InlineData(".NET 11.0.1", ".NET 11.0.0", true)]
    [InlineData(".NET 11.0.0", ".NET 11.0.0", true)]
    [InlineData(".NET 11.0.0", ".NET 11.1.0", false)]
    [InlineData(".NET 11.0.0", ".NET 12.0.0", false)]
    [InlineData(".NET 11.0.0", ".NET 10.0.11", false)]
    [InlineData(".NET 11.0.0", ".NET 11.0.0-rc.2.26504.105", false)]
    [InlineData(".NET 11.0.0-rc.2", ".NET 11.0.0-rc.2", true)]
    [InlineData(".NET 11.0.0-rc.2", ".NET 11.0.0", false)]
    [InlineData("Mono 11.0.0", ".NET 11.0.0", false)]
    public void A_servicing_patch_of_the_same_runtime_release_is_comparable(string recorded, string current, bool expected)
    {
        // Arrange
        var baseline = Baselines.Collection(Baselines.Measurement()) with { Runtime = recorded };
        var settings = Baselines.Collection() with { Runtime = current };

        // Act
        var comparable = AnalyzerRegressionGate.IsComparable(baseline, settings);

        // Assert
        comparable.ShouldBe(expected);
    }
}
