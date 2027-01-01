using System.Reflection;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the compilation set-up helper used by analyzer tests.</summary>
[TestScope(TestScope.Unit)]
public sealed class AnalyzerTestHarnessTests
{
    [Fact]
    public void Applies_default_usings_and_extra_metadata_references()
    {
        // Arrange
        var source = "public sealed class Sample { [Fact] public void Runs() { } }";
        Assembly[] references = [typeof(FactAttribute).Assembly];

        // Act
        var compilation = Roslyn.AnalyzerTestHarness.CreateCompilation(
            source,
            "using Xunit;\n",
            references);
        var diagnostics = compilation.GetDiagnostics(TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void Compilations_share_one_metadata_reference_per_extra_assembly()
    {
        // Arrange
        Assembly[] references = [typeof(FactAttribute).Assembly];
        var location = typeof(FactAttribute).Assembly.Location;

        // Act
        var first = Roslyn.AnalyzerTestHarness.CreateCompilation("class First;", string.Empty, references);
        var second = Roslyn.AnalyzerTestHarness.CreateCompilation("class Second;", string.Empty, references);

        // Assert
        second.References.Last(reference => reference.Display == location)
            .ShouldBeSameAs(first.References.Last(reference => reference.Display == location));
    }
}
