using System.Globalization;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for the SKSTYLE029 rule that requires a rule exemption to name its rule and explain itself.</summary>
public sealed class RuleExemptionAnalysisTests
{
    private const string DiagnosticId = "SKSTYLE029";

    [Theory]
    [InlineData("""[RuleExemption("SKSTYLE021", "Callers rely on the synchronous argument check.")]""")]
    [InlineData("""[RuleExemption(" skstyle021 ", "Callers rely on the synchronous argument check.")]""")]
    [InlineData("""[RuleExemption(reason: "Callers rely on the synchronous argument check.", ruleId: "SKSTYLE021")]""")]
    [InlineData("""[RuleExemption(Rules.Elided, Rules.Reason)]""")]
    [InlineData("""[Exempt("SKMED001", "The fixture invokes the behavior directly.")]""")]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemptionAttribute("SKMED020", "The fixture fixes the response type.")]""")]
    public async Task An_exemption_that_names_a_supported_rule_and_explains_itself_is_not_reported(string attribute)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, RuleExemptionScenario.Source(attribute));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""[RuleExemption("SKSTYLE021", "")]""", "Exemption from 'SKSTYLE021': give a reason that explains it; it is empty")]
    [InlineData("""[RuleExemption("SKSTYLE021", "   ")]""", "Exemption from 'SKSTYLE021': give a reason that explains it; it is empty")]
    [InlineData("""[RuleExemption("SKSTYLE021", "TODO")]""", "Exemption from 'SKSTYLE021': give a reason that explains it; 'TODO' is a placeholder")]
    [InlineData("""[RuleExemption("SKSTYLE021", Rules.Pending)]""", "Exemption from 'SKSTYLE021': give a reason that explains it; 'Pending' is a placeholder")]
    [InlineData("""[RuleExemption("SKSTYLE021", null!)]""", "Exemption from 'SKSTYLE021': give a reason that explains it; it has none")]
    [InlineData("""[RuleExemption("", "Callers rely on the synchronous argument check.")]""", "Exemption from '': name the rule it exempts from")]
    [InlineData("""[RuleExemption(" ", "Callers rely on the synchronous argument check.")]""", "Exemption from '': name the rule it exempts from")]
    [InlineData("""[Exempt("SKSTYLE021", "N/A")]""", "Exemption from 'SKSTYLE021': give a reason that explains it; 'N/A' is a placeholder")]
    public async Task An_exemption_without_a_rule_or_a_real_reason_is_reported(string attribute, string message)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, RuleExemptionScenario.Source(attribute));

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldBe(message);
    }

    [Theory]
    [InlineData("CA1031")]
    [InlineData("SKSTYLE009")]
    [InlineData("SKMED002")]
    public async Task An_exemption_from_a_rule_that_does_not_read_exemptions_is_reported(string ruleId)
    {
        // Arrange
        var source = RuleExemptionScenario.Source($$"""[RuleExemption("{{ruleId}}", "Callers rely on the synchronous argument check.")]""");

        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, source);

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            $"Exemption from '{ruleId}': no rule reads an exemption from it; only SKSTYLE021, SKSTYLE036, SKMED001 and SKMED020 do");
    }

    [Fact]
    public async Task The_diagnostic_points_at_the_attribute()
    {
        // Arrange
        var source = RuleExemptionScenario.Source("""[RuleExemption("SKSTYLE021", "TBD")]""");

        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, source);

        // Assert
        JustificationRuleScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe("""RuleExemption("SKSTYLE021", "TBD")""");
    }

    [Fact]
    public async Task A_same_named_attribute_from_another_namespace_is_not_reported()
    {
        // Arrange
        const string source = """
            namespace Custom
            {
                [System.AttributeUsage(System.AttributeTargets.All)]
                public sealed class RuleExemptionAttribute(string ruleId, string reason) : System.Attribute
                {
                    public string RuleId { get; } = ruleId;
                    public string Reason { get; } = reason;
                }

                public static class Loader
                {
                    [RuleExemption("", "")]
                    public static void Run() { }
                }
            }
            """;

        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_placeholder_list_is_configurable()
    {
        // Arrange
        var source = RuleExemptionScenario.Source("""[RuleExemption("SKSTYLE021", "Reviewed")]""");

        // Act
        var defaults = await JustificationRuleScenario.Analyze(DiagnosticId, source);
        var configured = await JustificationRuleScenario.Analyze(
            DiagnosticId,
            source,
            JustificationRuleScenario.Option("sharedkernel_style_justification_placeholders", "Reviewed"));

        // Assert
        defaults.ShouldBeEmpty();
        configured.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldEndWith("'Reviewed' is a placeholder", StringComparison.Ordinal);
    }
}
