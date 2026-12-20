using System.Globalization;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE034, which requires a justification that several suppressions share to be one constant.</summary>
public sealed class RepeatedJustificationAnalyzerTests
{
    private const string DiagnosticId = "SKSTYLE034";

    [Fact]
    public async Task Every_literal_of_a_repeated_justification_is_reported()
    {
        // Arrange
        const string source = """
            using System.Diagnostics.CodeAnalysis;
            using SharedKernel.CodeAnalysis;

            public static class Cleanup
            {
                [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "The caller gets every failure.")]
                public static void First() { }

                [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = @"The caller gets every failure. ")]
                public static void Second() { }

                [RuleExemption(RuleIds.SKSTYLE021, "The caller gets every failure.")]
                public static void Third() { }

                [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "The process ends right after.")]
                public static void Other() { }
            }
            """;

        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, source);

        // Assert
        diagnostics.OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start).Select(JustificationRuleScenario.Text).ShouldBe(
            ["\"The caller gets every failure.\"", "@\"The caller gets every failure. \"", "\"The caller gets every failure.\""]);
        diagnostics[0].GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            "Declare the justification 'The caller gets every failure.' once as a constant; 3 suppressions in this project repeat it");
    }

    [Fact]
    public async Task A_shared_constant_is_not_reported()
    {
        // Arrange
        const string source = """
            using System.Diagnostics.CodeAnalysis;
            using SharedKernel.CodeAnalysis;

            public static class Cleanup
            {
                private const string CallerGetsFailure = "The caller gets every failure.";

                [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = CallerGetsFailure)]
                public static void First() { }

                [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = CallerGetsFailure)]
                public static void Second() { }
            }
            """;

        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Repeated_empty_and_placeholder_texts_are_left_to_the_justification_rule()
    {
        // Arrange
        const string source = """
            using System.Diagnostics.CodeAnalysis;
            using SharedKernel.CodeAnalysis;

            public static class Cleanup
            {
                [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "TODO")]
                [SuppressMessage(RuleCategories.Usage, RuleIds.CA2213, Justification = "TODO")]
                [SuppressMessage(RuleCategories.Design, RuleIds.CA1000, Justification = "")]
                [SuppressMessage(RuleCategories.Design, RuleIds.CA1001, Justification = "")]
                public static void Run() { }
            }
            """;

        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
