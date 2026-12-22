namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Assertions about the text of a generated source file.</summary>
internal static class GeneratedSourceShouldExtensions
{
    /// <summary>Asserts that the generated source contains every fragment.</summary>
    /// <param name="generatedSource">The generated source text.</param>
    /// <param name="fragments">The expected fragments, compared ordinally.</param>
    public static void ShouldContainAll(this string generatedSource, params string[] fragments)
    {
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldContain(fragment, StringComparison.Ordinal);
        }
    }

    /// <summary>Asserts that the generated source contains none of the fragments.</summary>
    /// <param name="generatedSource">The generated source text.</param>
    /// <param name="fragments">The forbidden fragments, compared ordinally.</param>
    public static void ShouldContainNone(this string generatedSource, params string[] fragments)
    {
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldNotContain(fragment, StringComparison.Ordinal);
        }
    }
}
