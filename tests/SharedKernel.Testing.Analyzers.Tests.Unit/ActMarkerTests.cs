namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests for the SKTEST027 rule that requires an Act marker in each xUnit test method.</summary>
public sealed class ActMarkerTests
{
    [Theory]
    [InlineData("[Fact] public void Sample() { Check(Load()); }")]
    [InlineData("[Fact] public void Sample() => Check(Load());")]
    [InlineData("[Theory] [InlineData(1)] public void Sample(int value) {\n// Arrange\nCheck(value); }")]
    public async Task A_test_without_an_act_marker_is_reported(string member)
    {
        // Act
        var diagnostics = await ActMarkerScenario.Analyze(member);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("[Fact] public void Sample() {\n// Act\nCheck(Load()); }")]
    [InlineData("[Fact] public void Sample() {\n// Act, Assert\nCheck(Load()); }")]
    [InlineData("[Fact] public void Sample() {\n// Act: the second call\nCheck(Load()); }")]
    [InlineData("public void Sample() { Check(Load()); }")]
    [InlineData("[Fact] public void Sample() { }")]
    public async Task Other_methods_are_not_reported(string member)
    {
        // Act
        var diagnostics = await ActMarkerScenario.Analyze(member);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_single_statement_is_marked_act_and_assert()
    {
        // Act
        var (_, text) = await ActMarkerScenario.Fix("[Fact]\n    public void Sample()\n    {\n        Check(Load());\n    }");

        // Assert
        text.ShouldContain("        // Act, Assert\n        Check(Load());", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_result_followed_only_by_its_assertions_is_split()
    {
        // Act
        var (_, text) = await ActMarkerScenario.Fix("[Fact]\n    public void Sample()\n    {\n        var result = Load();\n        result.ShouldBe(1);\n    }");

        // Assert
        text.ShouldContain("        // Act\n        var result = Load();\n\n        // Assert\n        result.ShouldBe(1);", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Fact] public void Sample() => Check(Load());")]
    [InlineData("[Fact] public void Sample() {\n// Arrange\nCheck(Load()); }")]
    [InlineData("[Fact] public void Sample() { var value = Load(); Check(value); }")]
    [InlineData("[Fact] public void Sample() { var first = Load(); var second = Load(); first.ShouldBe(second); }")]
    public async Task No_fix_is_offered_when_the_act_is_not_obvious(string member)
    {
        // Act
        var (offered, _) = await ActMarkerScenario.Fix(member);

        // Assert
        offered.ShouldBe(0);
    }
}
