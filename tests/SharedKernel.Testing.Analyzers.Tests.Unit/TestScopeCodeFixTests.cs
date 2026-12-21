extern alias testingcodefixes;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests the code actions offered for SKTEST018.</summary>
public sealed class TestScopeCodeFixTests
{
    private const string DiagnosticId = TestingDiagnosticIds.XunitTestScope;
    private const string AllScopes = "unit;behavior;component;contract;ui-integration;integration;system;architecture";

    private const string Source = """
        namespace Demo;

        public sealed class TourTests
        {
            [Fact]
            public void Creates_a_tour()
            {
            }
        }
        """;

    [Fact]
    public async Task Missing_scope_offers_one_typed_action_per_allowed_scope()
    {
        // Arrange
        var scenario = await TestingCodeFixScenario.Reported(Source, DiagnosticId, "Creates_a_tour()", TestScopeDiagnosticProperties.Create("missing", AllScopes, typed: true));

        // Act
        var actions = await scenario.GetCodeActions();

        // Assert
        actions.Select(static action => action.Title).ShouldBe(
        [
            "Add TestScope(TestScope.Unit)",
            "Add TestScope(TestScope.Behavior)",
            "Add TestScope(TestScope.Component)",
            "Add TestScope(TestScope.Contract)",
            "Add TestScope(TestScope.UiIntegration)",
            "Add TestScope(TestScope.Integration)",
            "Add TestScope(TestScope.System)",
            "Add TestScope(TestScope.Architecture)",
        ]);
    }

    [Fact]
    public async Task Typed_action_adds_the_attribute_to_the_class()
    {
        // Arrange
        var scenario = await TestingCodeFixScenario.Reported(Source, DiagnosticId, "Creates_a_tour()", TestScopeDiagnosticProperties.Create("missing", AllScopes, typed: true));

        // Act
        var fix = await scenario.ApplyFix("Add TestScope(TestScope.UiIntegration)");

        // Assert
        const string attribute = "[global::SharedKernel.Testing.TestScope(global::SharedKernel.Testing.TestScope.UiIntegration)]";
        fix.UpdatedText.IndexOf(attribute, StringComparison.Ordinal).ShouldBeGreaterThan(-1);
        fix.UpdatedText.IndexOf(attribute, StringComparison.Ordinal).ShouldBeLessThan(fix.UpdatedText.IndexOf("class TourTests", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Trait_action_is_offered_when_the_typed_attribute_is_not_referenced()
    {
        // Arrange
        var scenario = await TestingCodeFixScenario.Reported(Source, DiagnosticId, "Creates_a_tour()", TestScopeDiagnosticProperties.Create("missing", "unit;integration", typed: false));

        // Act
        var fix = await scenario.ApplyFix("Add Trait(\"Scope\", \"integration\")");

        // Assert
        fix.OfferedCount.ShouldBe(2);
        fix.UpdatedText.ShouldContain("[global::Xunit.Trait(\"Scope\", \"integration\")]", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("conflicting")]
    public async Task Unknown_or_conflicting_scope_offers_no_action(string reason)
    {
        // Arrange
        var scenario = await TestingCodeFixScenario.Reported(Source, DiagnosticId, "Creates_a_tour()", TestScopeDiagnosticProperties.Create(reason, AllScopes, typed: true));

        // Act
        var actions = await scenario.GetCodeActions();

        // Assert
        actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Nested_test_class_receives_the_attribute_on_its_own_declaration()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Outer
            {
                public sealed class Inner
                {
                    [Fact]
                    public void Creates_a_tour()
                    {
                    }
                }
            }
            """;
        var scenario = await TestingCodeFixScenario.Reported(source, DiagnosticId, "Creates_a_tour()", TestScopeDiagnosticProperties.Create("missing", "unit", typed: true));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        const string attribute = "[global::SharedKernel.Testing.TestScope(global::SharedKernel.Testing.TestScope.Unit)]";
        fix.UpdatedText.IndexOf(attribute, StringComparison.Ordinal).ShouldBeGreaterThan(fix.UpdatedText.IndexOf("class Outer", StringComparison.Ordinal));
        fix.UpdatedText.IndexOf(attribute, StringComparison.Ordinal).ShouldBeLessThan(fix.UpdatedText.IndexOf("class Inner", StringComparison.Ordinal));
    }
}
