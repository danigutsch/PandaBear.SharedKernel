using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Specifies the complexity convention used by the CLI and the diagnostic.</summary>
public sealed class CognitiveComplexityTests
{
    [Theory]
    [InlineData("if (a) { while (b) { if (c) break; } }", 6)]
    [InlineData("if (a) {} else if (b) {} else { if (c) {} }", 5)]
    [InlineData("return a switch { true when b is true or false => 1, _ => 0 };", 1)]
    [InlineData("void Local() { if (a) {} } System.Action x = () => { if (b) {} };", 0)]
    public void Scores_control_flow_in_the_owning_routine(string statements, int expected)
    {
        // Arrange
        var tree = CSharpSyntaxTree.ParseText("class Sample { void Run() { " + statements + " } }", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var method = tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<MethodDeclarationSyntax>().ShouldHaveSingleItem();

        // Assert
        CognitiveComplexity.Measure(method).Sum(point => point.Cost).ShouldBe(expected);
    }

    [Fact]
    public async Task Diagnostic_respects_tree_threshold_and_points_to_both_decisions()
    {
        // Arrange
        const string id = "SKSTYLE020";
        var compilation = AnalyzerTestHarness.CreateCompilation("class Sample { void Run(bool flag) { if (flag) { while (flag) break; } } }");
        var analyzer = new CognitiveComplexityAnalyzer();

        // Act
        var defaults = await compilation.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        // Assert
        defaults.ShouldBeEmpty("a score of 3 is below the default threshold");

        compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
            new Dictionary<string, ReportDiagnostic> { [id] = ReportDiagnostic.Info }));
        var tree = compilation.SyntaxTrees.ShouldHaveSingleItem();
        var options = new StyleTestAnalyzerConfigOptionsProvider(syntaxTreeOptions:
            ImmutableDictionary<SyntaxTree, ImmutableDictionary<string, string>>.Empty.Add(tree,
                ImmutableDictionary<string, string>.Empty.Add("dotnet_code_quality.SKSTYLE020.threshold", "2")));
        var enabled = await compilation.WithAnalyzers([analyzer], new AnalyzerOptions([], options))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        var diagnostic = enabled.ShouldReportOnly(id);
        diagnostic.AdditionalLocations.Count.ShouldBe(2);
    }
}
