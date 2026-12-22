using Microsoft.CodeAnalysis;

namespace SharedKernel.Messaging.IntegrationEvents.SourceGenerator.Tests.Unit;

/// <summary>Assertions about what a generator run produced.</summary>
internal static class IntegrationGenerationShouldExtensions
{
    /// <summary>Asserts that the generated source contains every fragment.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="fragments">The expected source fragments, compared ordinally.</param>
    public static void ShouldGenerate(this IntegrationGeneration generation, params string[] fragments)
    {
        var generatedSource = generation.GeneratedSource;
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldContain(fragment, StringComparison.Ordinal);
        }
    }

    /// <summary>Asserts that the generated source contains none of the fragments.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="fragments">The forbidden source fragments, compared ordinally.</param>
    public static void ShouldNotGenerate(this IntegrationGeneration generation, params string[] fragments)
    {
        var generatedSource = generation.GeneratedSource;
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldNotContain(fragment, StringComparison.Ordinal);
        }
    }

    /// <summary>Asserts that the generated source has no envelope publisher, so consumed events are not delivered.</summary>
    /// <param name="generation">The generator run.</param>
    public static void ShouldNotGenerateEnvelopeDelivery(this IntegrationGeneration generation) =>
        generation.ShouldNotGenerate("GeneratedIntegrationEventEnvelopePublisher", "IEventEnvelopePublisher");

    /// <summary>Asserts that the generator added no source at all.</summary>
    /// <param name="generation">The generator run.</param>
    public static void ShouldGenerateNoSources(this IntegrationGeneration generation) =>
        generation.RunResult.Results.Single().GeneratedSources.ShouldBeEmpty();

    /// <summary>Asserts that the generator reported the diagnostic.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="id">The diagnostic id.</param>
    public static void ShouldReport(this IntegrationGeneration generation, string id) =>
        generation.RunResult.Diagnostics.Select(static diagnostic => diagnostic.Id).ShouldContain(id);

    /// <summary>Asserts that the generator reported the diagnostic exactly the given number of times.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="id">The diagnostic id.</param>
    /// <param name="count">The expected number of diagnostics.</param>
    public static void ShouldReport(this IntegrationGeneration generation, string id, int count) =>
        generation.Diagnostics(id).ShouldHaveCount(count);

    /// <summary>Asserts that the generator reported none of the diagnostics.</summary>
    /// <param name="generation">The generator run.</param>
    /// <param name="ids">The diagnostic ids.</param>
    public static void ShouldNotReport(this IntegrationGeneration generation, params string[] ids)
    {
        var reported = generation.RunResult.Diagnostics.Select(static diagnostic => diagnostic.Id).ToArray();
        foreach (var id in ids)
        {
            reported.ShouldNotContain(id);
        }
    }

    /// <summary>Asserts that the generator reported no diagnostic.</summary>
    /// <param name="generation">The generator run.</param>
    public static void ShouldReportNothing(this IntegrationGeneration generation) =>
        generation.RunResult.Diagnostics.ShouldBeEmpty();

    /// <summary>Asserts that the input compilation with the generated sources has no error.</summary>
    /// <param name="generation">The generator run.</param>
    public static void ShouldCompile(this IntegrationGeneration generation) =>
        generation.OutputCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(static diagnostic => diagnostic.ToString())
            .ShouldBeEmpty();
}
