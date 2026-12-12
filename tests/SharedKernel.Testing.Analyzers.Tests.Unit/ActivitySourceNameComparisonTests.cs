using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>
/// Tests which comparisons of <c>ActivitySource.Name</c> the SKTEST010 rule accepts as naming a source that the test cannot
/// compare by identity, and how it finds the assembly that a compared name belongs to.
/// </summary>
public sealed class ActivitySourceNameComparisonTests
{
    [Theory]
    [InlineData("source => string.Equals(\"System.Net.Http\", source.Name, StringComparison.Ordinal)", false)]
    [InlineData("source => source.Name != \"System.Net.Http\"", true)]
    [InlineData("source => object.Equals(source.Name, \"System.Net.Http\")", true)]
    [InlineData("source => source.Name.Contains(\"System.Net.Http\", StringComparison.Ordinal)", true)]
    [InlineData("source => source.Name == \"\"", true)]
    [InlineData("source => source.Name == null", true)]
    [InlineData("source => source.Name == source.Version", true)]
    public async Task Only_an_equality_or_prefix_match_with_a_constant_name_identifies_a_framework_source(string predicate, bool expectedDiagnostic)
    {
        // Arrange
        var source = $$"""
            using System.Diagnostics;
            public class Capture
            {
                public void Start()
                {
                    var listener = new ActivityListener { ShouldListenTo = {{predicate}} };
                }
            }
            """;
        var compilation = AnalyzerTestHarness.CreateCompilation(source);

        // Act
        var compilationErrors = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error);
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(compilation, new TestAnalyzerConfigOptionsProvider(ImmutableDictionary<string, string>.Empty));

        // Assert
        compilationErrors.ShouldBeEmpty();
        diagnostics.Count(static d => d.Id == "SKTEST010").ShouldBe(
            expectedDiagnostic ? 1 : 0,
            "A source is identified by name only when its name is compared for equality or as a prefix with a non-empty constant.");
    }

    [Theory]
    [InlineData("internal", false)]
    [InlineData("public", true)]
    public async Task An_assembly_without_a_namespace_of_its_name_is_searched_whole_for_an_accessible_source(string sourceAccessibility, bool expectedDiagnostic)
    {
        // Arrange
        var library = AnalyzerTestHarness.CreateCompilation($$"""
            using System.Diagnostics;
            namespace Acme.Instrumentation;
            public static class Telemetry
            {
                {{sourceAccessibility}} static readonly ActivitySource Source = new("Vendor.Tracing");
            }
            """, assemblyName: "Vendor.Tracing");
        const string consumer = """
            using System.Diagnostics;
            public class Capture
            {
                public void Start()
                {
                    var listener = new ActivityListener { ShouldListenTo = source => source.Name == "Vendor.Tracing" };
                }
            }
            """;
        var compilation = AnalyzerTestHarness.CreateCompilation(consumer).AddReferences(library.ToMetadataReference());

        // Act
        var compilationErrors = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error);
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(compilation, new TestAnalyzerConfigOptionsProvider(ImmutableDictionary<string, string>.Empty));

        // Assert
        compilationErrors.ShouldBeEmpty();
        diagnostics.Count(static d => d.Id == "SKTEST010").ShouldBe(
            expectedDiagnostic ? 1 : 0,
            "An assembly named by the literal owns it even when none of its namespaces has that name, so its public source must be compared by identity.");
    }
}
