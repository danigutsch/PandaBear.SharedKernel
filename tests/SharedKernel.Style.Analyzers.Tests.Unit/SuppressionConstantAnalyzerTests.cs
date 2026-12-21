using System.Globalization;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE033, which requires suppressions and exemptions to name rules and categories through constants.</summary>
public sealed class SuppressionConstantAnalyzerTests
{
    private const string DiagnosticId = "SKSTYLE033";

    [Theory]
    [InlineData("""[SuppressMessage("Design", RuleIds.CA1031, Justification = Why.Boundary)]""", "\"Design\"", "Replace \"Design\" with RuleCategories.Design")]
    [InlineData("""[SuppressMessage("API Design", RuleIds.RS0027, Justification = Why.Boundary)]""", "\"API Design\"", "Replace \"API Design\" with a constant, such as one of RuleCategories")]
    [InlineData("""[SuppressMessage(RuleCategories.Design, "CA1031", Justification = Why.Boundary)]""", "\"CA1031\"", "Replace \"CA1031\" with RuleIds.CA1031")]
    [InlineData("""[SuppressMessage(RuleCategories.Design, "CA1031:Do not catch general exception types", Justification = Why.Boundary)]""", "\"CA1031:Do not catch general exception types\"", "Replace \"CA1031:Do not catch general exception types\" with RuleIds.CA1031")]
    [InlineData("""[SuppressMessage(checkId: "ca1031", category: RuleCategories.Design, Justification = Why.Boundary)]""", "\"ca1031\"", "Replace \"ca1031\" with RuleIds.CA1031")]
    [InlineData("""[UnconditionalSuppressMessage(RuleCategories.Trimming, @"IL2026", Justification = Why.Boundary)]""", "@\"IL2026\"", "Replace @\"IL2026\" with RuleIds.IL2026")]
    [InlineData("""[Suppress("Design", RuleIds.CA1031, Justification = Why.Boundary)]""", "\"Design\"", "Replace \"Design\" with RuleCategories.Design")]
    [InlineData("""[RuleExemption("SKSTYLE021", Why.Boundary)]""", "\"SKSTYLE021\"", "Replace \"SKSTYLE021\" with RuleIds.SKSTYLE021")]
    [InlineData("""[RuleExemption(reason: Why.Boundary, ruleId: "SKSTYLE021")]""", "\"SKSTYLE021\"", "Replace \"SKSTYLE021\" with RuleIds.SKSTYLE021")]
    public async Task A_literal_category_or_rule_is_reported(string attribute, string literal, string message)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, SuppressionConstantScenario.Source(attribute));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        JustificationRuleScenario.Text(diagnostic).ShouldBe(literal);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(message);
    }

    [Theory]
    [InlineData("""[SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = Why.Boundary)]""")]
    [InlineData("""[SuppressMessage(Why.Category, Why.Rule, Justification = Why.Boundary)]""")]
    [InlineData("""[SuppressMessage(Why.Category, "S1135:Track uses of tags", Justification = Why.Boundary)]""")]
    [InlineData("""[RuleExemption(RuleIds.SKSTYLE021, Why.Boundary)]""")]
    [InlineData("""[Obsolete("Design")]""")]
    public async Task A_constant_an_unknown_rule_or_another_attribute_is_not_reported(string attribute)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, SuppressionConstantScenario.Source(attribute));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_project_without_the_constants_is_told_which_package_declares_them()
    {
        // Arrange
        const string source = """
            using System.Diagnostics.CodeAnalysis;

            [assembly: SuppressMessage("Design", "CA1031", Scope = "member", Target = "~M:Cleanup.Run", Justification = "The host logs it.")]
            """;

        // Act
        var diagnostics = await SuppressionConstantScenario.AnalyzeWithoutConstants(DiagnosticId, source);

        // Assert
        diagnostics.Select(static diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture)).ShouldBe(
        [
            "Replace \"Design\" with a constant; the PandaBear.SharedKernel.CodeAnalysis package declares RuleCategories and RuleIds",
            "Replace \"CA1031\" with a constant; the PandaBear.SharedKernel.CodeAnalysis package declares RuleCategories and RuleIds",
        ]);
    }
}
