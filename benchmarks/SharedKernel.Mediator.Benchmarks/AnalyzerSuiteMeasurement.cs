using System.Diagnostics;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>Measures one analyzer suite: warm analyzer runs, then the paired compiler comparison.</summary>
internal static class AnalyzerSuiteMeasurement
{
    /// <summary>Number of timed samples per suite.</summary>
    public const int Samples = 9;

    /// <summary>Number of analyzer runs per sample.</summary>
    public const int Iterations = 3;

    private const int Warmups = 10;

    /// <summary>Measures the suite once.</summary>
    /// <param name="suite">The analyzer and source workload name.</param>
    /// <param name="workload">The analyzer and its synthetic project.</param>
    /// <exception cref="InvalidOperationException">The project has errors, or the analyzer reports no or unstable diagnostics.</exception>
    public static async Task<AnalyzerRegressionMeasurement> Measure(string suite, AnalyzerRegressionWorkload workload)
    {
        var compilation = workload.CreateCompilation();
        var errors = compilation.GetDiagnostics().Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0)
        {
            throw new InvalidOperationException(suite + ": " + string.Join(Environment.NewLine, errors.Select(static error => error.ToString())));
        }

        for (var warmup = 0; warmup < Warmups; warmup++)
        {
            _ = await workload.Analyze(compilation).ConfigureAwait(false);
        }

        var times = new double[Samples];
        var cpuTimes = new double[Samples];
        var analyzerTimes = new double[Samples];
        var allocations = new long[Samples];
        var count = -1;
        for (var sample = 0; sample < Samples; sample++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var cpuStart = Environment.CpuUsage.TotalTime;
            var start = Stopwatch.GetTimestamp();
            var analyzerMilliseconds = 0d;
            for (var iteration = 0; iteration < Iterations; iteration++)
            {
                var result = await workload.Analyze(compilation).ConfigureAwait(false);
                var diagnostics = result.GetAllDiagnostics(workload.Analyzer);
                if (diagnostics.Any(static diagnostic => diagnostic.Id == "AD0001")
                    || diagnostics.Length == 0 || (count >= 0 && count != diagnostics.Length))
                {
                    throw new InvalidOperationException("Analyzer benchmark did not produce stable, nonempty diagnostics: " + suite);
                }

                count = diagnostics.Length;
                analyzerMilliseconds += result.AnalyzerTelemetryInfo[workload.Analyzer].ExecutionTime.TotalMilliseconds;
            }

            cpuTimes[sample] = (Environment.CpuUsage.TotalTime - cpuStart).TotalMilliseconds / Iterations;
            times[sample] = Stopwatch.GetElapsedTime(start).TotalMilliseconds / Iterations;
            analyzerTimes[sample] = analyzerMilliseconds / Iterations;
            allocations[sample] = (GC.GetTotalAllocatedBytes(precise: true) - before) / Iterations;
        }

        var compilerComparison = await PairedCompilerMeasurement.Measure(suite, compilation, workload.Analyze, count).ConfigureAwait(false);
        return new AnalyzerRegressionMeasurement(
            suite,
            SampleStatistics.Median(times),
            SampleStatistics.Median(cpuTimes),
            SampleStatistics.Median(analyzerTimes),
            SampleStatistics.Median(allocations),
            count,
            compilerComparison);
    }
}
