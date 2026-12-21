using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Domain.SourceGenerator.Tests.Unit;

/// <summary>Assertions about what a domain generator run produced.</summary>
internal static class DomainGenerationShouldExtensions
{
    /// <summary>Asserts that one generated file contains every fragment.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="hintName">The hint name of the generated file.</param>
    /// <param name="fragments">The expected source fragments, compared ordinally.</param>
    public static void ShouldGenerateIn(this DomainGeneration generation, string hintName, params string[] fragments)
    {
        var generatedSource = generation.Source(hintName);
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldContain(fragment, StringComparison.Ordinal);
        }
    }

    /// <summary>Asserts that one generated file contains none of the fragments.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="hintName">The hint name of the generated file.</param>
    /// <param name="fragments">The forbidden source fragments, compared ordinally.</param>
    public static void ShouldNotGenerateIn(this DomainGeneration generation, string hintName, params string[] fragments)
    {
        var generatedSource = generation.Source(hintName);
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldNotContain(fragment, StringComparison.Ordinal);
        }
    }

    /// <summary>Asserts that the generator added a file for every hint name.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="hintNames">The expected hint names.</param>
    public static void ShouldGenerateFiles(this DomainGeneration generation, params string[] hintNames)
    {
        var generatedSources = generation.RunResult.Results.Single().GeneratedSources;
        foreach (var hintName in hintNames)
        {
            generatedSources.ShouldContain(source => string.Equals(source.HintName, hintName, StringComparison.Ordinal));
        }
    }

    /// <summary>Asserts that the generator added exactly one file.</summary>
    /// <param name="generation">The generator run.</param>
    public static void ShouldGenerateSingleSource(this DomainGeneration generation) =>
        generation.RunResult.Results.Single().GeneratedSources.ShouldHaveSingleItem();

    /// <summary>Asserts that the generator reported no diagnostic.</summary>
    /// <param name="generation">The generator run.</param>
    public static void ShouldReportNothing(this DomainGeneration generation) =>
        generation.RunResult.Diagnostics.ShouldBeEmpty();

    /// <summary>Asserts that the generator reported one diagnostic only, with the id.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="id">The expected diagnostic id.</param>
    public static void ShouldReportOnly(this DomainGeneration generation, string id) =>
        generation.RunResult.Diagnostics.ShouldHaveSingleItem().Id.ShouldBe(id);

    /// <summary>Asserts that the generator reported one diagnostic only: an error with the id.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="id">The expected diagnostic id.</param>
    public static void ShouldReportOnlyError(this DomainGeneration generation, string id)
    {
        var diagnostic = generation.RunResult.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe(id);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
    }

    /// <summary>Asserts that the generator reported one diagnostic only: an error with the id whose message names the fragment.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="id">The expected diagnostic id.</param>
    /// <param name="messageFragment">The text the invariant message must contain.</param>
    public static void ShouldReportOnlyError(this DomainGeneration generation, string id, string messageFragment)
    {
        generation.ShouldReportOnlyError(id);
        generation.RunResult.Diagnostics.ShouldHaveSingleItem()
            .GetMessage(CultureInfo.InvariantCulture).ShouldContain(messageFragment, StringComparison.Ordinal);
    }

    /// <summary>Asserts that the input compilation with the generated sources has no error.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="userMessage">Why the sources must compile.</param>
    public static void ShouldCompile(this DomainGeneration generation, string userMessage = "The generated sources must compile.") =>
        generation.OutputCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(static diagnostic => diagnostic.ToString())
            .ShouldBeEmpty(userMessage);
}
