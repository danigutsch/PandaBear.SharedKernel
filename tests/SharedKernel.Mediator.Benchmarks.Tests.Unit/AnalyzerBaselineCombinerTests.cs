namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>Tests that independent collections combine into per-field medians, and only when they measured the same thing.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.RegressionGateCapability)]
public sealed class AnalyzerBaselineCombinerTests
{
    private const string OtherSuite = "DomainAnalyzer/10";

    [Fact]
    public void Combined_baseline_holds_the_median_of_every_field_in_the_order_of_the_first_collection()
    {
        // Arrange
        AnalyzerRegressionBaseline[] inputs =
        [
            Baselines.Collection(Baselines.Measurement(1.1, 900, milliseconds: 4), Baselines.Measurement(2.0, suite: OtherSuite)),
            Baselines.Collection(Baselines.Measurement(2.0, suite: OtherSuite), Baselines.Measurement(1.5, 1_300, milliseconds: 9)),
            Baselines.Collection(Baselines.Measurement(1.3, 1_000, milliseconds: 5), Baselines.Measurement(4.0, suite: OtherSuite)),
        ];

        // Act
        var combination = AnalyzerBaselineCombiner.Combine(inputs);

        // Assert
        combination.Error.ShouldBeNull();
        var combined = combination.Baseline.ShouldNotBeNull();
        combined.CombinedRuns.ShouldBe(3);
        combined.Measurements.Select(static item => item.Suite).ShouldBe([Baselines.Suite, OtherSuite]);
        var suite = combined.Measurements[0];
        suite.Milliseconds.ShouldBe(5);
        suite.AllocatedBytes.ShouldBe(1_000);
        suite.CompilerComparison.MedianPairedCpuRatio.ShouldBe(1.3);
        suite.CompilerComparison.CpuRatioSpread.ShouldBe(new RatioSpread(1.3, 1.3, 0));
        combined.Measurements[1].CompilerComparison.MedianPairedElapsedRatio.ShouldBe(2.0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Fewer_than_three_or_an_even_number_of_collections_cannot_be_combined(int count)
    {
        // Arrange
        var inputs = Enumerable.Repeat(Baselines.Collection(Baselines.Measurement()), count).ToArray();

        // Act
        var combination = AnalyzerBaselineCombiner.Combine(inputs);

        // Assert
        combination.Baseline.ShouldBeNull();
        combination.Error.ShouldBe($"Combine an odd number of collections, at least 3; got {count}.");
    }

    [Fact]
    public void Already_combined_collection_cannot_be_combined_again()
    {
        // Arrange
        var single = Baselines.Collection(Baselines.Measurement());
        AnalyzerRegressionBaseline[] inputs = [single, single with { CombinedRuns = 5 }, single];

        // Act
        var combination = AnalyzerBaselineCombiner.Combine(inputs);

        // Assert
        combination.Error.ShouldBe("Input 2 is not a single collection with measurements.");
    }

    [Fact]
    public void Collections_from_different_settings_cannot_be_combined()
    {
        // Arrange
        var single = Baselines.Collection(Baselines.Measurement());
        AnalyzerRegressionBaseline[] inputs = [single, single, single with { Runtime = ".NET 11.0.1" }];

        // Act
        var combination = AnalyzerBaselineCombiner.Combine(inputs);

        // Assert
        combination.Error.ShouldNotBeNull().ShouldStartWith("Input 3 differs from input 1", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("repeated")]
    [InlineData("other")]
    public void Collections_must_hold_the_same_suites_each_once(string mismatch)
    {
        // Arrange
        var single = Baselines.Collection(Baselines.Measurement(), Baselines.Measurement(suite: OtherSuite));
        var mismatched = mismatch switch
        {
            "missing" => Baselines.Collection(Baselines.Measurement()),
            "repeated" => Baselines.Collection(Baselines.Measurement(), Baselines.Measurement()),
            _ => Baselines.Collection(Baselines.Measurement(), Baselines.Measurement(suite: "IOAnalyzer/10")),
        };
        AnalyzerRegressionBaseline[] inputs = [single, mismatched, single];

        // Act
        var combination = AnalyzerBaselineCombiner.Combine(inputs);

        // Assert
        combination.Error.ShouldBe("Input 2 does not hold the same suites as input 1, each once.");
    }

    [Fact]
    public void Collections_that_disagree_on_a_diagnostic_count_cannot_be_combined()
    {
        // Arrange
        AnalyzerRegressionBaseline[] inputs =
        [
            Baselines.Collection(Baselines.Measurement(diagnostics: 10)),
            Baselines.Collection(Baselines.Measurement(diagnostics: 11)),
            Baselines.Collection(Baselines.Measurement(diagnostics: 10)),
        ];

        // Act
        var combination = AnalyzerBaselineCombiner.Combine(inputs);

        // Assert
        combination.Error.ShouldBe("The inputs report different diagnostic counts for " + Baselines.Suite + ".");
    }

    [Fact]
    public void Collection_without_a_paired_ratio_cannot_be_combined()
    {
        // Arrange
        var complete = Baselines.Measurement();
        var incomplete = complete with { CompilerComparison = complete.CompilerComparison with { ElapsedRatioSpread = null } };
        AnalyzerRegressionBaseline[] inputs = [Baselines.Collection(complete), Baselines.Collection(incomplete), Baselines.Collection(complete)];

        // Act
        var combination = AnalyzerBaselineCombiner.Combine(inputs);

        // Assert
        combination.Error.ShouldBe("An input lacks a paired ratio or its spread for " + Baselines.Suite + ".");
    }
}
