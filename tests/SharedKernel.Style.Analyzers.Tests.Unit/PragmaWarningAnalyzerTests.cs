using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE025, which requires a justification comment on each pragma disable, and SKSTYLE026, which requires a restore.</summary>
public sealed class PragmaWarningAnalyzerTests
{
    private const string JustificationId = "SKSTYLE025";
    private const string RestoreId = "SKSTYLE026";

    [Theory]
    [InlineData("#pragma warning disable CA1822", "CA1822", "it has none")]
    [InlineData("#pragma warning disable CA1822 //", "CA1822", "it is empty")]
    [InlineData("#pragma warning disable CA1822 // TODO", "CA1822", "'TODO' is a placeholder")]
    [InlineData("#pragma warning disable CA1822, CA1031", "CA1822, CA1031", "it has none")]
    [InlineData("#pragma warning disable 1591", "CS1591", "it has none")]
    [InlineData("#pragma warning disable", "(all warnings)", "it has none")]
    public async Task A_disable_without_a_trailing_justification_is_reported(string directive, string codes, string reason)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(JustificationId, JustificationRuleScenario.PragmaRestored(directive));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        JustificationRuleScenario.Text(diagnostic).ShouldStartWith(directive, StringComparison.Ordinal);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            $"Explain in a comment after '#pragma warning disable {codes}' on the same line why the warning does not apply: {reason}");
    }

    [Theory]
    [InlineData("#pragma warning disable CA1822 // The instance keeps the public contract of the plug-in interface.")]
    [InlineData("#pragma warning restore CA1822")]
    public async Task A_justified_disable_or_a_restore_is_not_reported(string directive)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(JustificationId, JustificationRuleScenario.PragmaRestored(directive));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_placeholder_list_applies_to_pragma_comments()
    {
        // Arrange
        var source = JustificationRuleScenario.PragmaRestored("#pragma warning disable CA1822 // Reviewed");

        // Act
        var defaults = await JustificationRuleScenario.Analyze(JustificationId, source);
        var configured = await JustificationRuleScenario.Analyze(
            JustificationId,
            source,
            JustificationRuleScenario.Option("sharedkernel_style_justification_placeholders", "Reviewed"));

        // Assert
        defaults.ShouldBeEmpty();
        configured.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("#pragma warning disable CA1822 // The plug-in contract needs an instance method.\n        public int Value() => 1;\n", "CA1822")]
    [InlineData("#pragma warning disable CA1822, CA1031 // Reasons.\n        public int Value() => 1;\n#pragma warning restore CA1031\n", "CA1822")]
    [InlineData("#pragma warning disable // Reasons.\n        public int Value() => 1;\n#pragma warning restore CA1822\n", "(all warnings)")]
    [InlineData("#pragma warning disable CA1822 // Reasons.\n#pragma warning restore CA1822\n#pragma warning disable CA1822 // Again.\n        public int Value() => 1;\n", "CA1822")]
    public async Task A_disable_inside_code_without_a_later_restore_is_reported(string members, string codes)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(RestoreId, JustificationRuleScenario.PragmaType(members));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldStartWith($"'#pragma warning disable {codes}' stays in effect", StringComparison.Ordinal);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData("#pragma warning disable CA1822 // Reasons.\n        public int Value() => 1;\n#pragma warning restore CA1822\n")]
    [InlineData("#pragma warning disable CA1822 // Reasons.\n        public int Value() => 1;\n#pragma warning restore\n")]
    [InlineData("#pragma warning disable 1591 // Reasons.\n        public int Value() => 1;\n#pragma warning restore CS1591\n")]
    [InlineData("#pragma warning disable ca1822 // Reasons.\n        public int Value() => 1;\n#pragma warning restore CA1822\n")]
    public async Task A_restored_disable_is_not_reported(string members)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(RestoreId, JustificationRuleScenario.PragmaType(members));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("#pragma warning disable CS0618 // Every test here covers the obsolete overload.\n")]
    [InlineData("#pragma warning disable CS0618 // Every test here covers the obsolete overload.\nusing System.Text;\n")]
    public async Task A_disable_before_the_first_declaration_is_a_whole_file_scope(string header)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(RestoreId, header + JustificationRuleScenario.PragmaType("public int Value() => 1;"));

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
