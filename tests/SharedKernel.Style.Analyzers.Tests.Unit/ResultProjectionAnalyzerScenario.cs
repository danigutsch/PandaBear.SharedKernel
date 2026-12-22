using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Results;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Runs the optional projection rule against source with controlled assembly references.</summary>
internal static class ResultProjectionAnalyzerScenario
{
    private const string DiagnosticId = "SKSTYLE019";

    /// <summary>Compiles the source and returns what the enabled projection rule and the analyzer reported.</summary>
    public static async Task<ResultProjectionAnalysis> Analyze(
        string source, bool withResults = true, OutputKind outputKind = OutputKind.DynamicallyLinkedLibrary)
    {
        var compilation = Testing.Roslyn.AnalyzerTestHarness.CreateCompilation(
            source,
            string.Empty,
            [typeof(Result).Assembly]);
        if (!withResults)
        {
            compilation = compilation.RemoveReferences(compilation.References.Where(static reference =>
                string.Equals(Path.GetFileNameWithoutExtension(reference.Display), "SharedKernel.Results", StringComparison.Ordinal)));
            if (compilation.GetTypeByMetadataName("SharedKernel.Results.Result`1") is not null)
            {
                throw new InvalidOperationException("The scenario could not remove the Results reference.");
            }
        }

        compilation = compilation.WithOptions(compilation.Options.WithOutputKind(outputKind).WithSpecificDiagnosticOptions(
            new Dictionary<string, ReportDiagnostic> { [DiagnosticId] = ReportDiagnostic.Warn }));
        var ct = TestContext.Current.CancellationToken;
        ScenarioCompilation.ThrowIfBroken(compilation, ct);
        var diagnostics = await compilation.WithAnalyzers([new StyleAnalyzer()]).GetAnalyzerDiagnosticsAsync(ct);
        return new ResultProjectionAnalysis(
            [.. diagnostics.Where(static diagnostic => diagnostic.Id == DiagnosticId)],
            [.. diagnostics.Where(static diagnostic => diagnostic.Id == "AD0001")]);
    }
}
