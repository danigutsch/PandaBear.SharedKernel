using Microsoft.CodeAnalysis;

namespace SharedKernel.AuditTrail.SourceGenerator.Tests.Unit;

/// <summary>Assertions about what one audit trail generator run produced.</summary>
internal static class AuditTrailGeneratorRunShouldExtensions
{
    /// <summary>Asserts that the generated source contains every fragment.</summary>
    /// <param name="run">The generator run.</param>
    /// <param name="fragments">The expected source fragments, compared ordinally.</param>
    public static void ShouldGenerate(this AuditTrailGeneratorRun run, params string[] fragments)
    {
        var generatedSource = AuditTrailGeneratorTestHarness.GetGeneratedSource(run.RunResult);
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldContain(fragment, StringComparison.Ordinal);
        }
    }

    /// <summary>Asserts that the generated source contains none of the fragments.</summary>
    /// <param name="run">The generator run.</param>
    /// <param name="fragments">The forbidden source fragments, compared ordinally.</param>
    public static void ShouldNotGenerate(this AuditTrailGeneratorRun run, params string[] fragments)
    {
        var generatedSource = AuditTrailGeneratorTestHarness.GetGeneratedSource(run.RunResult);
        foreach (var fragment in fragments)
        {
            generatedSource.ShouldNotContain(fragment, StringComparison.Ordinal);
        }
    }

    /// <summary>Asserts that the generator added no source at all.</summary>
    /// <param name="run">The generator run.</param>
    public static void ShouldGenerateNoSources(this AuditTrailGeneratorRun run) =>
        run.RunResult.Results.Single().GeneratedSources.ShouldBeEmpty();

    /// <summary>Asserts that the generator reported no diagnostic.</summary>
    /// <param name="run">The generator run.</param>
    public static void ShouldReportNothing(this AuditTrailGeneratorRun run) => run.Diagnostics.ShouldBeEmpty();

    /// <summary>Asserts that the generator reported the diagnostic.</summary>
    /// <param name="run">The generator run.</param>
    /// <param name="id">The diagnostic id.</param>
    public static void ShouldReport(this AuditTrailGeneratorRun run, string id) =>
        run.Diagnostics.ShouldContain(diagnostic => diagnostic.Id == id);

    /// <summary>Asserts that the generator reported the diagnostic exactly the given number of times.</summary>
    /// <param name="run">The generator run.</param>
    /// <param name="id">The diagnostic id.</param>
    /// <param name="count">The expected number of diagnostics.</param>
    public static void ShouldReport(this AuditTrailGeneratorRun run, string id, int count) =>
        run.Diagnostics.Where(diagnostic => diagnostic.Id == id).ToArray().ShouldHaveCount(count);

    /// <summary>Asserts that the input compilation with the generated sources has no error.</summary>
    /// <param name="run">The generator run.</param>
    public static void ShouldCompile(this AuditTrailGeneratorRun run) =>
        run.OutputCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(static diagnostic => diagnostic.ToString())
            .ShouldBeEmpty();
}
