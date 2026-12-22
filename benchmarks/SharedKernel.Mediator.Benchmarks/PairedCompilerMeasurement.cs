using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>Times a fresh compilation with and without one analyzer in alternating pairs.</summary>
internal static class PairedCompilerMeasurement
{
    /// <summary>Number of timed pairs per suite.</summary>
    public const int PairCount = 11;

    /// <summary>Measures the two arms with fresh compilations from identical inputs on each sample.</summary>
    /// <param name="suite">The analyzer and source workload name.</param>
    /// <param name="template">The parsed syntax trees, compilation options, and metadata references.</param>
    /// <param name="analyze">The diagnostic analyzer pass for the treatment arm.</param>
    /// <param name="expectedDiagnostics">The diagnostic count produced by the standard warm measurement.</param>
    public static async Task<AnalyzerCompilerComparison> Measure(
        string suite,
        CSharpCompilation template,
        Func<CSharpCompilation, Task<AnalysisResult>> analyze,
        int expectedDiagnostics)
    {
        _ = await MeasureArm(suite, template, analyze: null, expectedDiagnostics).ConfigureAwait(false);
        _ = await MeasureArm(suite, template, analyze, expectedDiagnostics).ConfigureAwait(false);

        var compilerOnly = new ArmSample[PairCount];
        var compilerAndAnalyzer = new ArmSample[PairCount];
        for (var pair = 0; pair < PairCount; pair++)
        {
            // WHY: a blocking collection before the pair keeps garbage from earlier work out of both arms. Nothing is collected between
            // the arms, so alternating the first arm balances the garbage that the first arm leaves to the second.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (pair % 2 == 0)
            {
                compilerOnly[pair] = await MeasureArm(suite, template, analyze: null, expectedDiagnostics).ConfigureAwait(false);
                compilerAndAnalyzer[pair] = await MeasureArm(suite, template, analyze, expectedDiagnostics).ConfigureAwait(false);
            }
            else
            {
                compilerAndAnalyzer[pair] = await MeasureArm(suite, template, analyze, expectedDiagnostics).ConfigureAwait(false);
                compilerOnly[pair] = await MeasureArm(suite, template, analyze: null, expectedDiagnostics).ConfigureAwait(false);
            }
        }

        return AnalyzerCompilerComparison.FromPairs(compilerOnly, compilerAndAnalyzer);
    }

    private static async Task<ArmSample> MeasureArm(
        string suite,
        CSharpCompilation template,
        Func<CSharpCompilation, Task<AnalysisResult>>? analyze,
        int expectedDiagnostics)
    {
        var cpuStart = Environment.CpuUsage.TotalTime;
        var start = Stopwatch.GetTimestamp();
        var compilation = CSharpCompilation.Create(template.AssemblyName, template.SyntaxTrees, template.References, template.Options);
        var emit = compilation.Emit(Stream.Null);
        var analysis = emit.Success && analyze is not null ? await analyze(compilation).ConfigureAwait(false) : null;
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var cpu = (Environment.CpuUsage.TotalTime - cpuStart).TotalMilliseconds;

        if (!emit.Success)
        {
            var errors = emit.Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            throw new InvalidOperationException(suite + ": " + string.Join(Environment.NewLine, errors));
        }

        if (analysis is not null)
        {
            var diagnostics = analysis.GetAllDiagnostics();
            if (diagnostics.Length != expectedDiagnostics || diagnostics.Any(static diagnostic => diagnostic.Id == "AD0001"))
            {
                throw new InvalidOperationException("The compiler comparison did not produce the measured analyzer diagnostics: " + suite);
            }
        }

        return new ArmSample(elapsed, cpu);
    }
}
