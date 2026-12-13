namespace SharedKernel.Blazor.Analyzers.Tests.Unit;

/// <summary>Tests that the analyzer reports component loops that render rows, items or components without a key (SKBLZ003) only where intended.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.ComponentStateCapability)]
public sealed class KeyedLoopAnalyzerTests
{
    [Theory]
    [InlineData("builder.OpenElement(0, \"tr\");")]
    [InlineData("builder.OpenElement(0, \"li\");")]
    [InlineData("builder.OpenComponent<Row>(0);")]
    public async Task A_loop_that_renders_rows_items_or_components_without_a_key_is_reported(string open)
    {
        // Arrange
        var source = KeyedLoopSources.Page(open, "builder.CloseElement();");

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe(BlazorDiagnosticIds.MissingKey);
        AnalyzerTestHarness.GetReportedLine(diagnostic).ShouldContain(open, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_keyed_loop_is_not_reported()
    {
        // Arrange
        var source = KeyedLoopSources.Page("builder.OpenElement(0, \"tr\");", "builder.SetKey(item);\n            builder.CloseElement();");

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("foreach (var (id, name) in _pairs)")]
    [InlineData("foreach ((int id, string name) in _pairs)")]
    public async Task A_loop_that_deconstructs_its_items_is_reported_without_a_key(string loop)
    {
        // Arrange
        var source = KeyedLoopSources.Page("builder.OpenElement(0, \"tr\");", "builder.CloseElement();", loop);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(BlazorDiagnosticIds.MissingKey);
    }

    [Fact]
    public async Task A_keyed_loop_that_deconstructs_its_items_is_not_reported()
    {
        // Arrange
        var source = KeyedLoopSources.Page("builder.OpenElement(0, \"tr\");", "builder.SetKey(id);\n            builder.CloseElement();", "foreach (var (id, name) in _pairs)");

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_key_of_a_nested_deconstructing_loop_does_not_count_for_the_outer_loop()
    {
        // Arrange
        var source = KeyedLoopSources.Page(
            "builder.OpenElement(0, \"tr\");",
            "foreach (var (id, name) in _pairs) { builder.OpenElement(1, \"li\"); builder.SetKey(id); builder.CloseElement(); }\n            builder.CloseElement();");

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        AnalyzerTestHarness.GetReportedLine(diagnostics.ShouldHaveSingleItem()).ShouldContain("\"tr\"", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Options_and_other_elements_are_not_reported()
    {
        // Arrange
        var source = KeyedLoopSources.Page("builder.OpenElement(0, \"option\");", "builder.CloseElement();");

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_loop_in_a_class_that_is_not_a_component_is_not_reported()
    {
        // Arrange
        const string source = """
            using Microsoft.AspNetCore.Components.Rendering;

            namespace Demo;

            public sealed class Renderer
            {
                public void Render(RenderTreeBuilder builder, List<int> items)
                {
                    foreach (var item in items)
                    {
                        builder.OpenElement(0, "tr");
                        builder.CloseElement();
                    }
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
