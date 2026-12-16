using Microsoft.CodeAnalysis;
using static SharedKernel.AspNetCore.Analyzers.Tests.Unit.DiagnosticSuppressionProbe;

namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Proves which ways of switching off the service-boundary rules the compiler honours, and which it ignores.</summary>
public sealed class NotConfigurableDiagnosticsTests
{
    private const string InvalidCatalog = "orders | assembly | Contoso.Orders.Api\norders | assembly\n";

    [Theory]
    [InlineData(ServiceBoundaryTestHarness.HttpRuleId)]
    [InlineData(ServiceBoundaryTestHarness.CatalogRuleId)]
    public static void The_rules_declare_themselves_not_configurable(string id)
    {
        // Arrange
        var analyzer = new ServiceBoundaryHttpAnalyzer();

        // Act
        var descriptor = analyzer.SupportedDiagnostics.Single(candidate => candidate.Id == id);

        // Assert
        descriptor.CustomTags.ShouldContain(WellKnownDiagnosticTags.NotConfigurable);
    }

    [Theory]
    [InlineData(Attempt.None)]
    [InlineData(Attempt.NoWarn)]
    [InlineData(Attempt.EditorConfigSeverityNone)]
    [InlineData(Attempt.GlobalConfigSeverityNone)]
    [InlineData(Attempt.EditorConfigSeveritySuggestion)]
    [InlineData(Attempt.EditorConfigAllAnalyzersNone)]
    [InlineData(Attempt.EditorConfigCategoryNone)]
    public async Task A_cross_service_call_is_still_reported_when_the_project_tries_to_configure_the_rule_away(Attempt attempt)
    {
        // Arrange & Act
        var diagnostics = await Run(attempt);

        // Assert
        var reported = diagnostics.ShouldHaveSingleItem(static diagnostic => diagnostic.Id == ServiceBoundaryTestHarness.HttpRuleId);
        reported.Severity.ShouldBe(DiagnosticSeverity.Warning);
        reported.IsSuppressed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(Attempt.None)]
    [InlineData(Attempt.NoWarn)]
    [InlineData(Attempt.EditorConfigSeverityNone)]
    [InlineData(Attempt.GlobalConfigSeverityNone)]
    [InlineData(Attempt.EditorConfigAllAnalyzersNone)]
    [InlineData(Attempt.EditorConfigCategoryNone)]
    public async Task An_invalid_catalog_is_still_reported_when_the_project_tries_to_configure_the_rule_away(Attempt attempt)
    {
        // Arrange & Act
        var diagnostics = await Run(attempt, InvalidCatalog);

        // Assert
        diagnostics.ShouldContain(diagnostic => diagnostic.Id == ServiceBoundaryTestHarness.CatalogRuleId);
    }

    [Fact]
    public async Task A_pragma_does_not_hide_the_rule()
    {
        // Arrange & Act
        var diagnostics = await Run(Attempt.Pragma);

        // Assert
        diagnostics.ShouldHaveSingleItem(static diagnostic => diagnostic.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData(Attempt.SuppressMessageOnMember)]
    [InlineData(Attempt.SuppressMessageGlobal)]
    public async Task SuppressMessage_still_hides_the_rule_which_the_repository_verifier_rejects(Attempt attempt)
    {
        // Arrange & Act
        var diagnostics = await Run(attempt);

        // Assert
        diagnostics.ShouldNotContain(diagnostic => diagnostic.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }
}
