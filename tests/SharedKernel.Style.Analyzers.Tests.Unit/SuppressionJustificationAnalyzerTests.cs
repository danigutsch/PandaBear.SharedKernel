using System.Globalization;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE024, which requires every suppression attribute to state a real justification.</summary>
public sealed class SuppressionJustificationAnalyzerTests
{
    private const string DiagnosticId = "SKSTYLE024";

    [Theory]
    [InlineData("""[SuppressMessage("Design", "CA1031")]""", "CA1031", "it has none")]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = "")]""", "CA1031", "it is empty")]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = "   ")]""", "CA1031", "it is empty")]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = "<Pending>")]""", "CA1031", "'<Pending>' is a placeholder")]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = "todo")]""", "CA1031", "'todo' is a placeholder")]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = null)]""", "CA1031", "it has none")]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = Reasons.Pending)]""", "CA1031", "'<Pending>' is a placeholder")]
    [InlineData("""[UnconditionalSuppressMessage("Trimming", "IL2026")]""", "IL2026", "it has none")]
    [InlineData("""[System.Diagnostics.CodeAnalysis.SuppressMessageAttribute("Design", "CA1031", MessageId = "x")]""", "CA1031", "it has none")]
    [InlineData("""[Suppress("Design", "CA1031")]""", "CA1031", "it has none")]
    public async Task A_suppression_without_a_real_justification_is_reported(string attribute, string checkId, string reason)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, JustificationRuleScenario.SuppressionSource(attribute));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        $"[{JustificationRuleScenario.Text(diagnostic)}]".ShouldBe(attribute);
        diagnostic.GetMessage(CultureInfo.InvariantCulture)
            .ShouldBe($"Give the suppression of '{checkId}' a Justification that explains it: {reason}");
    }

    [Theory]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = "The host logs every exception before it reaches this boundary.")]""")]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = Reasons.Boundary)]""")]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = "Logged by " + "the host.")]""")]
    [InlineData("""[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The serialized types are preserved by the source generator.")]""")]
    [InlineData("""[Obsolete("Use Run instead.")]""")]
    public async Task A_justified_suppression_or_another_attribute_is_not_reported(string attribute)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, JustificationRuleScenario.SuppressionSource(attribute));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_assembly_level_suppression_is_checked()
    {
        // Arrange
        const string source = """
            using System.Diagnostics.CodeAnalysis;

            [assembly: SuppressMessage("Design", "CA1031", Scope = "member", Target = "~M:Cleanup.Run")]
            [assembly: SuppressMessage("Design", "CA1062", Scope = "member", Target = "~M:Cleanup.Run", Justification = "The caller is generated and never passes null.")]
            """;

        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, source, path: "GlobalSuppressions.cs");

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldContain("'CA1031'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_same_named_attribute_from_another_namespace_is_not_reported()
    {
        // Arrange
        const string source = """
            namespace Custom
            {
                [System.AttributeUsage(System.AttributeTargets.All)]
                public sealed class SuppressMessageAttribute(string category, string checkId) : System.Attribute
                {
                    public string Category { get; } = category;
                    public string CheckId { get; } = checkId;
                }

                public static class Cleanup
                {
                    [SuppressMessage("Design", "CA1031")]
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
        var source = JustificationRuleScenario.SuppressionSource("""[SuppressMessage("Design", "CA1031", Justification = "Reviewed")]""");

        // Act
        var defaults = await JustificationRuleScenario.Analyze(DiagnosticId, source);
        var configured = await JustificationRuleScenario.Analyze(
            DiagnosticId,
            source,
            JustificationRuleScenario.Option("sharedkernel_style_justification_placeholders", "<Pending>, reviewed"));
        var replaced = await JustificationRuleScenario.Analyze(
            DiagnosticId,
            JustificationRuleScenario.SuppressionSource("""[SuppressMessage("Design", "CA1031", Justification = "TODO")]"""),
            JustificationRuleScenario.Option("sharedkernel_style_justification_placeholders", "Reviewed"));

        // Assert
        defaults.ShouldBeEmpty();
        configured.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldEndWith("'Reviewed' is a placeholder", StringComparison.Ordinal);
        replaced.ShouldBeEmpty();
    }
}
