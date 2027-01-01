using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>One analyzer with the synthetic project that makes it report diagnostics.</summary>
/// <param name="analyzer">The analyzer under measurement.</param>
/// <param name="source">The source of the synthetic project.</param>
internal sealed class AnalyzerRegressionWorkload(DiagnosticAnalyzer analyzer, string source)
{
    private const bool ConcurrentAnalysis = false;
    private const bool LogAnalyzerExecutionTime = true;
    private const bool ReportSuppressedDiagnostics = false;

    private CompilationWithAnalyzersOptions? _analysisOptions;

    /// <summary>Gets the analyzer under measurement.</summary>
    public DiagnosticAnalyzer Analyzer { get; } = analyzer;

    /// <summary>Gets the source of the synthetic project.</summary>
    public string Source { get; } = source;

    /// <summary>Gets the assembly name of the synthetic project, for analyzers that apply to named assemblies only.</summary>
    public string? AssemblyName { get; init; }

    /// <summary>Gets the output kind of the synthetic project; an executable has an entry point.</summary>
    public OutputKind OutputKind { get; init; } = OutputKind.DynamicallyLinkedLibrary;

    /// <summary>Gets the additional files that the analyzer reads through its options.</summary>
    public ImmutableArray<AdditionalText> AdditionalFiles { get; init; } = [];

    /// <summary>Gets the diagnostic severities that the synthetic project sets, for rules that are disabled by default.</summary>
    public ImmutableDictionary<string, ReportDiagnostic> DiagnosticOptions { get; init; } = ImmutableDictionary<string, ReportDiagnostic>.Empty;

    /// <summary>Creates the compilation of the synthetic project.</summary>
    public CSharpCompilation CreateCompilation()
    {
        var compilation = AssemblyName is null
            ? BenchmarkCompilationFactory.CreateCompilation(Source)
            : BenchmarkCompilationFactory.CreateCompilation(Source, AssemblyName);
        return compilation.WithOptions(compilation.Options.WithOutputKind(OutputKind).WithSpecificDiagnosticOptions(DiagnosticOptions));
    }

    /// <summary>Runs the analyzer over a compilation with the additional files of the workload.</summary>
    /// <param name="compilation">The compilation to analyze.</param>
    public async Task<AnalysisResult> Analyze(CSharpCompilation compilation)
    {
        _analysisOptions ??= new CompilationWithAnalyzersOptions(
            new AnalyzerOptions(AdditionalFiles), null, ConcurrentAnalysis, LogAnalyzerExecutionTime, ReportSuppressedDiagnostics);
        return await compilation.WithAnalyzers([Analyzer], _analysisOptions).GetAnalysisResultAsync(CancellationToken.None).ConfigureAwait(false);
    }
}
