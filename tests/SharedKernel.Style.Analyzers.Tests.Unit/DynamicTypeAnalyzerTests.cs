using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE027, which reports every use of the dynamic type.</summary>
public sealed class DynamicTypeAnalyzerTests
{
    private const string DiagnosticId = "SKSTYLE027";

    [Theory]
    [InlineData("public void Run() { dynamic value = 1; Console.WriteLine(value); }")]
    [InlineData("public void Run(dynamic value) { }")]
    [InlineData("public dynamic Value { get; } = 1;")]
    [InlineData("private dynamic _value = 1;")]
    [InlineData("public dynamic Load() => 1;")]
    [InlineData("public void Run(object value) { var cast = (dynamic)value; }")]
    [InlineData("public List<dynamic> Values { get; } = [];")]
    [InlineData("public void Run() { Func<dynamic, int> read = static value => 1; }")]
    public async Task Each_spelled_dynamic_type_is_reported(string member)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, JustificationRuleScenario.DynamicSource(member));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        JustificationRuleScenario.Text(diagnostic).ShouldBe("dynamic");
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData("public void Run() { var dynamic = 1; Console.WriteLine(dynamic); }")]
    [InlineData("public void Run(object value) { var text = value.ToString(); }")]
    [InlineData("public sealed class dynamicHelper { }")]
    public async Task Other_uses_of_the_word_or_static_types_are_not_reported(string member)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, JustificationRuleScenario.DynamicSource(member));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_local_inferred_from_a_dynamic_expression_is_reported_only_where_dynamic_is_written()
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, JustificationRuleScenario.DynamicSource("public void Run(dynamic value) { var copy = value; Console.WriteLine(copy); }"));

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }
}
