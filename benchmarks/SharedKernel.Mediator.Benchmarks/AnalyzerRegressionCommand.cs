using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>Collects, checks or combines performance baselines for the shipped diagnostic analyzers.</summary>
internal static class AnalyzerRegressionCommand
{
    /// <summary>The usage line printed for malformed arguments.</summary>
    public const string Usage =
        "Use --analyzer-regression collect|check <baseline.json>, or --analyzer-regression combine <output.json> <input.json>... "
        + "with an odd number of inputs, at least three.";

    private const int SchemaVersion = 5;
    private const int UsageExitCode = 2;
    private static readonly int[] SourceCounts = [10, 100, 500];
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Runs one mode and returns the process exit code: 0 for success, 1 for a regression, 2 for incomparable input or usage.</summary>
    /// <param name="arguments">The mode followed by its paths.</param>
    public static async Task<int> Run(string[] arguments)
    {
        switch (arguments)
        {
            case ["collect", var path]:
                return await Collect(path).ConfigureAwait(false);
            case ["check", var path]:
                return await Check(path).ConfigureAwait(false);
            case ["combine", var output, .. var inputs] when inputs.Length >= AnalyzerBaselineCombiner.MinimumInputs && inputs.Length % 2 == 1:
                return await Combine(output, inputs).ConfigureAwait(false);
            default:
                await Console.Error.WriteLineAsync(Usage).ConfigureAwait(false);
                return UsageExitCode;
        }
    }

    private static AnalyzerRegressionBaseline CurrentSettings() => new(
        SchemaVersion,
        RuntimeInformation.FrameworkDescription,
        RuntimeInformation.OSDescription,
        RuntimeInformation.ProcessArchitecture.ToString(),
        Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
        Environment.GetEnvironmentVariable("COMPlus_TieredCompilation"),
        SourceCounts,
        AnalyzerSuiteMeasurement.Samples,
        AnalyzerSuiteMeasurement.Iterations,
        PairedCompilerMeasurement.PairCount,
        AnalyzerRegressionGate.TimingMetric,
        AnalyzerRegressionGate.MaximumCompilerOverheadRatio,
        AnalyzerRegressionGate.MaximumAllocationRatio,
        CombinedRuns: 1,
        Measurements: []);

    /// <summary>Lists every measured suite: each workload at each source count, named after its analyzer and count.</summary>
    public static IEnumerable<(string Suite, AnalyzerRegressionWorkload Workload)> Suites() =>
        from sourceCount in SourceCounts
        from workload in AnalyzerRegressionWorkloads.Create(sourceCount)
        select (workload.Analyzer.GetType().Name + "/" + sourceCount.ToString(CultureInfo.InvariantCulture), workload);

    private static async Task<int> Collect(string path)
    {
        var measurements = new List<AnalyzerRegressionMeasurement>();
        foreach (var (suite, workload) in Suites())
        {
            measurements.Add(await MeasureAndReport(suite, workload, retry: false).ConfigureAwait(false));
        }

        await Write(path, CurrentSettings() with { Measurements = [.. measurements] }).ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> Check(string path)
    {
        var baseline = await Read(path).ConfigureAwait(false);
        if (baseline is null || !AnalyzerRegressionGate.IsComparable(baseline, CurrentSettings()))
        {
            await Console.Error.WriteLineAsync(
                "Incomparable analyzer baseline. Use the recorded runtime, OS, architecture, tiering, workload settings and gate metric.").ConfigureAwait(false);
            return UsageExitCode;
        }

        var suites = Suites().ToArray();
        var expected = (baseline.Measurements ?? []).DistinctBy(static item => item.Suite).ToDictionary(static item => item.Suite, StringComparer.Ordinal);
        if (expected.Count != baseline.Measurements?.Length || expected.Count != suites.Length || !suites.All(suite => expected.ContainsKey(suite.Suite)))
        {
            await Console.Error.WriteLineAsync("The analyzer baseline inventory does not match the measured suites.").ConfigureAwait(false);
            return UsageExitCode;
        }

        var failed = false;
        foreach (var (suite, workload) in suites)
        {
            failed |= await CheckSuite(baseline, expected[suite], suite, workload).ConfigureAwait(false);
        }

        return failed ? 1 : 0;
    }

    private static async Task<bool> CheckSuite(
        AnalyzerRegressionBaseline baseline,
        AnalyzerRegressionMeasurement expected,
        string suite,
        AnalyzerRegressionWorkload workload)
    {
        var first = await MeasureAndReport(suite, workload, retry: false).ConfigureAwait(false);
        var verdict = AnalyzerRegressionGate.Evaluate(baseline, expected, first);
        var firstOutcome = verdict.Outcome;
        AnalyzerSuiteOutcome? retryOutcome = null;
        if (firstOutcome == AnalyzerSuiteOutcome.TimingExceeded)
        {
            var second = await MeasureAndReport(suite, workload, retry: true).ConfigureAwait(false);
            verdict = AnalyzerRegressionGate.Evaluate(baseline, expected, second);
            retryOutcome = verdict.Outcome;
            await Console.Error.WriteLineAsync(
                "Analyzer regression retry: " + suite + ": " + baseline.GateMetric + " was "
                + AnalyzerRegressionGate.FormatRatio(first, baseline.GateMetric) + ", then "
                + AnalyzerRegressionGate.FormatRatio(second, baseline.GateMetric) + " against baseline "
                + AnalyzerRegressionGate.FormatRatio(expected, baseline.GateMetric) + "; the retry "
                + (retryOutcome == AnalyzerSuiteOutcome.Passed ? "passed." : "did not pass.")).ConfigureAwait(false);
        }

        if (!AnalyzerRegressionGate.Fails(firstOutcome, retryOutcome))
        {
            return false;
        }

        await Console.Error.WriteLineAsync("Analyzer regression threshold exceeded or baseline invalid: " + suite + ": " + verdict.Reason + ".")
            .ConfigureAwait(false);
        return true;
    }

    private static async Task<int> Combine(string output, IReadOnlyList<string> inputs)
    {
        var baselines = new List<AnalyzerRegressionBaseline>();
        foreach (var input in inputs)
        {
            if (await Read(input).ConfigureAwait(false) is not { } baseline)
            {
                await Console.Error.WriteLineAsync("Not an analyzer baseline: " + input).ConfigureAwait(false);
                return UsageExitCode;
            }

            baselines.Add(baseline);
        }

        var combination = AnalyzerBaselineCombiner.Combine(baselines);
        if (combination.Baseline is null)
        {
            await Console.Error.WriteLineAsync("Incomparable analyzer baselines. " + combination.Error).ConfigureAwait(false);
            return UsageExitCode;
        }

        await Write(output, combination.Baseline).ConfigureAwait(false);
        return 0;
    }

    private static async Task<AnalyzerRegressionMeasurement> MeasureAndReport(string suite, AnalyzerRegressionWorkload workload, bool retry)
    {
        var measurement = await AnalyzerSuiteMeasurement.Measure(suite, workload).ConfigureAwait(false);
        var line = JsonSerializer.SerializeToNode(measurement)!.AsObject();
        line["Retry"] = retry;
        Console.WriteLine(line.ToJsonString());
        return measurement;
    }

    private static async Task<AnalyzerRegressionBaseline?> Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<AnalyzerRegressionBaseline>(await BoundedReader.ReadAllText(path, BoundedReader.TextFileLimit, CancellationToken.None).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync("Cannot read " + path + ": " + exception.Message).ConfigureAwait(false);
            return null;
        }
    }

    private static async Task Write(string path, AnalyzerRegressionBaseline baseline) =>
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(baseline, JsonOptions) + Environment.NewLine).ConfigureAwait(false);
}
