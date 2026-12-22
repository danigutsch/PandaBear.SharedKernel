using Microsoft.CodeAnalysis;

namespace SharedKernel.Results.SourceGenerator.Tests.Unit;

/// <summary>Assertions about what an error catalog generator run produced.</summary>
internal static class CatalogRunShouldExtensions
{
    /// <summary>Asserts that the generated error catalog contains every fragment.</summary>
    /// <param name="runResult">The generator run.</param>
    /// <param name="fragments">The expected source fragments, compared ordinally.</param>
    public static void ShouldGenerateCatalog(this GeneratorDriverRunResult runResult, params string[] fragments)
    {
        var generatedSource = GeneratorTestHarness.GetGeneratedSource(runResult);
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldContain(fragment, StringComparison.Ordinal);
        }
    }

    /// <summary>Asserts that the generator added no source at all.</summary>
    /// <param name="runResult">The generator run.</param>
    public static void ShouldGenerateNothing(this GeneratorDriverRunResult runResult) =>
        runResult.Results.Single().GeneratedSources.ShouldBeEmpty();
}
