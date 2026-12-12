using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE023, which requires an empty catch block to explain itself in a comment.</summary>
public sealed class EmptyCatchAnalyzerTests
{
    private const string DiagnosticId = "SKSTYLE023";

    [Theory]
    [InlineData("catch { }", "it has no comment")]
    [InlineData("catch (IOException) { }", "it has no comment")]
    [InlineData("catch (IOException exception) when (exception.HResult == 5) { }", "it has no comment")]
    [InlineData("catch (IOException) { // TODO\n }", "'TODO' is a placeholder")]
    [InlineData("catch (IOException) { /* ignored */ }", "'ignored' is a placeholder")]
    [InlineData("catch (IOException) { // too short\n }", "the comment is shorter than 10 characters")]
    [InlineData("catch (IOException) { //\n }", "it has no comment")]
    public async Task An_empty_catch_without_an_explaining_comment_is_reported(string catchClause, string reason)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, JustificationRuleScenario.EmptyCatchSource(catchClause));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        JustificationRuleScenario.Text(diagnostic).ShouldBe("catch");
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldEndWith(reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("catch (IOException) { // The file may already be gone; deleting it is best effort.\n }")]
    [InlineData("catch (IOException exception) when (exception.HResult == 5)\n{\n    // A locked file is retried on the next sweep.\n}")]
    [InlineData("catch (IOException) { /* The file may already be gone. */ }")]
    [InlineData("catch (IOException) { } // The file may already be gone.")]
    [InlineData("catch (IOException) { Console.WriteLine(); }")]
    [InlineData("catch (IOException) { throw; }")]
    public async Task An_explained_or_non_empty_catch_is_not_reported(string catchClause)
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, JustificationRuleScenario.EmptyCatchSource(catchClause));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_minimum_comment_length_and_placeholders_are_configurable()
    {
        // Arrange
        var source = JustificationRuleScenario.EmptyCatchSource("catch (IOException) { // Gone.\n }");

        // Act
        var defaults = await JustificationRuleScenario.Analyze(DiagnosticId, source);
        var shorter = await JustificationRuleScenario.Analyze(DiagnosticId, source, JustificationRuleScenario.Option("sharedkernel_style_empty_catch_comment_min_length", "3"));
        var placeholder = await JustificationRuleScenario.Analyze(
            DiagnosticId,
            source,
            JustificationRuleScenario.Option("sharedkernel_style_empty_catch_comment_min_length", "3").Add("sharedkernel_style_justification_placeholders", "Skip, Gone"));
        var invalid = await JustificationRuleScenario.Analyze(DiagnosticId, source, JustificationRuleScenario.Option("sharedkernel_style_empty_catch_comment_min_length", "short"));

        // Assert
        defaults.ShouldHaveSingleItem();
        shorter.ShouldBeEmpty();
        placeholder.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldEndWith("'Gone.' is a placeholder", StringComparison.Ordinal);
        invalid.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Generated_code_is_not_reported()
    {
        // Act
        var diagnostics = await JustificationRuleScenario.Analyze(DiagnosticId, JustificationRuleScenario.EmptyCatchSource("catch { }"), path: "TestSource.g.cs");

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void The_rule_is_an_enabled_warning_with_a_help_link()
    {
        // Act
        var descriptor = new StyleAnalyzer().SupportedDiagnostics.ShouldHaveSingleItem(static item => item.Id == DiagnosticId);

        // Assert
        descriptor.IsEnabledByDefault.ShouldBeTrue();
        descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Warning);
        descriptor.HelpLinkUri.ShouldEndWith("README.md#skstyle023", StringComparison.Ordinal);
    }
}
