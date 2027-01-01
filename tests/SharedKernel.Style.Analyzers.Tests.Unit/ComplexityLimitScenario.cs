using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Runs the complexity rule over source with the target and allowance files of the code metrics gate.</summary>
/// <param name="targets">The JSON text of the target file.</param>
/// <param name="allowances">The JSON text of the allowance file.</param>
internal sealed class ComplexityLimitScenario(string targets, string allowances = "[]")
{
    /// <summary>A target file that accepts a score of 2.</summary>
    public const string TargetOfTwo = """{ "coupling": { "max": 40 }, "cognitiveComplexity": { "max": 2 } }""";

    private const string Options = """
        [targets.json]
        build_metadata.AdditionalFiles.SharedKernelCodeMetrics = targets
        [allowances.json]
        build_metadata.AdditionalFiles.SharedKernelCodeMetrics = allowances
        """;

    /// <summary>Returns the diagnostics of the rule.</summary>
    /// <param name="source">The C# source.</param>
    /// <param name="options">More <c>.editorconfig</c> text.</param>
    public async Task<ImmutableArray<Diagnostic>> Analyze(string source, string options = "")
    {
        ImmutableArray<AdditionalText> files =
        [
            new TestAdditionalText("targets.json", targets),
            new TestAdditionalText("allowances.json", allowances),
            new TestAdditionalText("unrelated.json", "not JSON"),
        ];
        return await AnalyzerRun.GetDiagnostics(
            AnalyzerTestHarness.CreateCompilation(source, path: "src/Parsing/Reader.cs"),
            new CognitiveComplexityAnalyzer(),
            files,
            new AnalyzerConfigTextOptionsProvider(Options + "\n" + options),
            TestContext.Current.CancellationToken);
    }

    /// <summary>Returns the diagnostics of a project that gives the compiler no file with limits.</summary>
    /// <param name="source">The C# source.</param>
    /// <param name="absent">The value of the property that states that the checkout lacks the files.</param>
    public static async Task<ImmutableArray<Diagnostic>> AnalyzeWithoutFiles(string source, string absent) =>
        await AnalyzerRun.GetDiagnostics(
            AnalyzerTestHarness.CreateCompilation(source),
            new CognitiveComplexityAnalyzer(),
            [],
            new AnalyzerConfigTextOptionsProvider($"is_global = true\nbuild_property.SharedKernelCodeMetricsAbsent = {absent}"),
            TestContext.Current.CancellationToken);

    /// <summary>Returns one allowance row.</summary>
    /// <param name="symbol">The signature of the routine.</param>
    /// <param name="actual">The recorded score.</param>
    /// <param name="metric">The metric that the row records.</param>
    public static string Allowance(string symbol, int actual, string metric = "cognitiveComplexity") =>
        $$"""{ "symbol": "{{symbol}}", "metric": "{{metric}}", "actual": {{actual}} }""";
}
