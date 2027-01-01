using System.Globalization;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Specifies how the complexity rule applies the target and the allowances of the code metrics gate.</summary>
public sealed class ComplexityLimitTests
{
    private const string ScoreOfThree = "class Reader { void Run(int? count) { if (count > 0) { while (count > 1) break; } } }";
    private const string FileLocalScoreOfThree = "file class Reader { void Run(int? count) { if (count > 0) { while (count > 1) break; } } }";

    [Fact]
    public async Task The_target_of_the_metrics_gate_replaces_the_default_threshold()
    {
        // Arrange
        var scenario = new ComplexityLimitScenario(ComplexityLimitScenario.TargetOfTwo);

        // Act
        var diagnostics = await scenario.Analyze(ScoreOfThree);

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture)
            .ShouldBe("Cognitive complexity is 3, exceeding the configured threshold of 2");
    }

    [Theory]
    [InlineData("Reader.Run(int?)", 3, "cognitiveComplexity", 0)]
    [InlineData("Reader.Run(int?)", 4, "cognitiveComplexity", 0)]
    [InlineData("Reader.Run(int?)", 2, "cognitiveComplexity", 1)]
    [InlineData("Reader.Run(int)", 3, "cognitiveComplexity", 1)]
    [InlineData("Reader.Run(int?)", 3, "branchComplexity", 1)]
    public async Task An_allowance_accepts_the_recorded_score_of_its_own_routine(string symbol, int actual, string metric, int expected)
    {
        // Arrange
        var allowance = ComplexityLimitScenario.Allowance(symbol, actual, metric);
        var scenario = new ComplexityLimitScenario(ComplexityLimitScenario.TargetOfTwo, $"[{allowance}]");

        // Act
        var diagnostics = await scenario.Analyze(ScoreOfThree);

        // Assert
        diagnostics.Length.ShouldBe(expected);
    }

    [Theory]
    [InlineData("Parsing/Reader.cs", 0)]
    [InlineData("Writing/Reader.cs", 1)]
    [InlineData("ing/Reader.cs", 1)]
    public async Task An_allowance_of_a_file_local_type_applies_to_its_own_file(string file, int expected)
    {
        // Arrange
        var allowance = $$"""{ "symbol": "Reader.Run(int?)", "file": "{{file}}", "metric": "cognitiveComplexity", "actual": 3 }""";
        var scenario = new ComplexityLimitScenario(ComplexityLimitScenario.TargetOfTwo, $"[{allowance}]");

        // Act
        var diagnostics = await scenario.Analyze(FileLocalScoreOfThree);

        // Assert
        diagnostics.Length.ShouldBe(expected);
    }

    [Fact]
    public async Task A_threshold_in_the_editorconfig_takes_precedence_over_the_target()
    {
        // Arrange
        var scenario = new ComplexityLimitScenario(ComplexityLimitScenario.TargetOfTwo);

        // Act
        var diagnostics = await scenario.Analyze(ScoreOfThree, "[*.cs]\ndotnet_code_quality.SKSTYLE020.threshold = 3");

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{", "[]", "'targets.json'")]
    [InlineData("""{ "cognitiveComplexity": { "max": "many" } }""", "[]", "'targets.json'")]
    [InlineData("{}", """[{ "metric": "cognitiveComplexity", "actual": 3 }]""", "An allowance has no 'symbol'.")]
    [InlineData("{}", """[{ "metric": "cognitiveComplexity", "symbol": "Reader.Run()" }]""", "No 'actual' for 'Reader.Run()'.")]
    public async Task An_invalid_file_is_reported_instead_of_ignored(string targets, string allowances, string reason)
    {
        // Arrange
        var scenario = new ComplexityLimitScenario(targets, allowances);

        // Act
        var diagnostics = await scenario.Analyze(ScoreOfThree);

        // Assert
        var message = diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture);
        message.ShouldContain("Invalid code metrics file", StringComparison.Ordinal);
        message.ShouldContain(reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("true", 0)]
    [InlineData("false", 1)]
    [InlineData("", 1)]
    public async Task A_checkout_without_the_limits_is_not_judged(string absent, int expected)
    {
        // Arrange
        var decisions = string.Concat(Enumerable.Repeat("if (count > 0) { } ", 16));
        var source = $"class Reader {{ void Run(int count) {{ {decisions}}} }}";

        // Act
        var diagnostics = await ComplexityLimitScenario.AnalyzeWithoutFiles(source, absent);

        // Assert
        diagnostics.Length.ShouldBe(expected);
    }

    [Fact]
    public async Task A_repeated_allowance_is_reported()
    {
        // Arrange
        var allowance = ComplexityLimitScenario.Allowance("Reader.Run(int?)", 3);
        var scenario = new ComplexityLimitScenario("{}", $"[{allowance}, {allowance}]");

        // Act
        var diagnostics = await scenario.Analyze(ScoreOfThree);

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldContain("Repeated allowance", StringComparison.Ordinal);
    }
}
