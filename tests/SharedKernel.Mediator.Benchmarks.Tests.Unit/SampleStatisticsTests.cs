namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>Tests the order statistics that the paired ratios and the combined baseline rest on.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.RegressionGateCapability)]
public sealed class SampleStatisticsTests
{
    [Theory]
    [InlineData(new[] { 3.0, 1.0, 2.0 }, 2.0)]
    [InlineData(new[] { 4.0, 1.0, 3.0, 2.0 }, 2.5)]
    [InlineData(new[] { 7.0 }, 7.0)]
    public void Median_of_doubles_is_the_middle_value_or_the_mean_of_the_two_middle_values(double[] values, double expected)
    {
        // Arrange
        var sample = values;

        // Act
        var median = SampleStatistics.Median(sample);

        // Assert
        median.ShouldBe(expected);
    }

    [Fact]
    public void Median_of_an_even_count_of_longs_is_the_lower_middle_value()
    {
        // Arrange
        long[] sample = [40, 10, 30, 20];

        // Act
        var median = SampleStatistics.Median(sample);

        // Assert
        median.ShouldBe(20);
    }

    [Fact]
    public void Median_and_spread_reject_an_empty_sample()
    {
        // Arrange
        double[] empty = [];

        // Act
        var median = new Func<object?>(() => SampleStatistics.Median(empty)).ShouldThrow<ArgumentException>();
        var longMedian = new Func<object?>(() => SampleStatistics.Median(Array.Empty<long>())).ShouldThrow<ArgumentException>();
        var spread = new Func<object?>(() => SampleStatistics.Spread(empty)).ShouldThrow<ArgumentException>();

        // Assert
        median.ParamName.ShouldBe("values");
        longMedian.ParamName.ShouldBe("values");
        spread.ParamName.ShouldBe("values");
    }

    [Fact]
    public void Spread_reports_the_extremes_and_the_interpolated_interquartile_range()
    {
        // Arrange
        double[] sample = [5, 1, 4, 2, 3];

        // Act
        var spread = SampleStatistics.Spread(sample);

        // Assert
        spread.ShouldBe(new RatioSpread(1, 5, 2));
    }

    [Fact]
    public void Paired_ratios_divide_each_treatment_by_its_own_control_and_skip_pairs_without_control_time()
    {
        // Arrange
        double[] treatment = [3, 8, 5];
        double[] control = [2, 0, 4];

        // Act
        var ratios = SampleStatistics.PairedRatios(treatment, control);

        // Assert
        ratios.ShouldBe([1.5, 1.25]);
    }

    [Fact]
    public void Paired_ratios_reject_arms_of_different_lengths()
    {
        // Arrange
        double[] treatment = [1, 2];
        double[] control = [1];

        // Act
        var exception = new Func<object?>(() => SampleStatistics.PairedRatios(treatment, control)).ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("control");
    }

    [Fact]
    public void Compiler_comparison_has_no_ratio_when_no_pair_has_control_time()
    {
        // Arrange
        ArmSample[] compilerOnly = [new(0, 0), new(0, 0)];
        ArmSample[] compilerAndAnalyzer = [new(2, 2), new(4, 4)];

        // Act
        var comparison = AnalyzerCompilerComparison.FromPairs(compilerOnly, compilerAndAnalyzer);

        // Assert
        comparison.MedianPairedCpuRatio.ShouldBeNull();
        comparison.CpuRatioSpread.ShouldBeNull();
        comparison.GatedRatio(AnalyzerTimingMetric.PairedCpuRatio).ShouldBeNull();
        comparison.CompilerAndAnalyzerMilliseconds.ShouldBe(3);
    }

    [Fact]
    public void Compiler_comparison_gates_on_the_ratio_that_the_metric_names()
    {
        // Arrange
        ArmSample[] compilerOnly = [new(10, 4), new(10, 4)];
        ArmSample[] compilerAndAnalyzer = [new(20, 6), new(20, 6)];

        // Act
        var comparison = AnalyzerCompilerComparison.FromPairs(compilerOnly, compilerAndAnalyzer);

        // Assert
        comparison.GatedRatio(AnalyzerTimingMetric.PairedElapsedRatio).ShouldBe(2);
        comparison.GatedRatio(AnalyzerTimingMetric.PairedCpuRatio).ShouldBe(1.5);
    }
}
