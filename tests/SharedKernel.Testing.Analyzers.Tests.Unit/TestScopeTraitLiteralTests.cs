extern alias testingcodefixes;

using System.Collections.Immutable;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests that SKTEST009 treats TestScope as the canonical form of a literal Scope trait.</summary>
public sealed class TestScopeTraitLiteralTests
{
    private const string DiagnosticId = TestingDiagnosticIds.XunitTraitConstantUsage;
    private const string TypedReplacement = "global::SharedKernel.Testing.TestScope(global::SharedKernel.Testing.TestScope.UiIntegration)";

    [Fact]
    public async Task Literal_scope_trait_reports_the_typed_attribute_as_replacement()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [Trait("Scope", "ui-integration")]
            public sealed class TourTests
            {
                [Fact]
                public void Creates_a_tour()
                {
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetDiagnosticsById(DiagnosticId, source);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Properties["Replacement"].ShouldBe(TypedReplacement);
        diagnostic.Properties["Kind"].ShouldBe("TestScope");
    }

    [Fact]
    public async Task Literal_scope_trait_with_a_value_outside_the_scope_set_keeps_the_constant_advice()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [Trait("Scope", "bogus")]
            public sealed class TourTests
            {
                [Fact]
                public void Creates_a_tour()
                {
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetDiagnosticsById(DiagnosticId, source);

        // Assert
        diagnostics.ShouldNotContain(static diagnostic => diagnostic.Properties.ContainsKey("Kind"));
    }

    [Fact]
    public async Task Code_fix_replaces_the_trait_with_the_typed_attribute()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [Trait("Scope", "ui-integration")]
            public sealed class TourTests
            {
                [Fact]
                public void Creates_a_tour()
                {
                }
            }
            """;
        var properties = ImmutableDictionary<string, string?>.Empty
            .Add("Replacement", TypedReplacement)
            .Add("Kind", "TestScope");
        var scenario = await TestingCodeFixScenario.Reported(source, DiagnosticId, "Trait(\"Scope\", \"ui-integration\")", properties);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldReplace("Trait", "[global::SharedKernel.Testing.TestScope(global::SharedKernel.Testing.TestScope.UiIntegration)]");
    }
}
