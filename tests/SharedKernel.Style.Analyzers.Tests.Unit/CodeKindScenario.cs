using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Runs the style analyzers over the same source as production, test or benchmark code.</summary>
internal static class CodeKindScenario
{
    /// <summary>The attribute that marks a BenchmarkDotNet benchmark.</summary>
    public const string BenchmarkAttribute = """
        namespace BenchmarkDotNet.Attributes
        {
            public sealed class BenchmarkAttribute : System.Attribute { }
        }

        """;

    /// <summary>Returns a type whose documented method throws an exception that its documentation leaves out.</summary>
    public static string Throwing(string accessibility) => $$"""
        {{accessibility}} sealed class Helper
        {
            /// <summary>Runs.</summary>
            public void Run() => throw new InvalidOperationException();
        }
        """;

    /// <summary>Returns the diagnostics of one rule in a compilation that references no test framework.</summary>
    public static async Task<ImmutableArray<Diagnostic>> Production(string source, string diagnosticId) => await Analyze(source, diagnosticId, testCode: false);

    /// <summary>Returns the diagnostics of one rule in a compilation that references xUnit.</summary>
    public static async Task<ImmutableArray<Diagnostic>> Tests(string source, string diagnosticId) => await Analyze(source, diagnosticId, testCode: true);

    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source, string diagnosticId, bool testCode)
    {
        var compilation = Testing.Roslyn.AnalyzerTestHarness.CreateCompilation(
            source, "using System;\nusing System.IO;\nusing System.Threading;\nusing System.Threading.Tasks;\n");
        compilation = testCode ? compilation : compilation.WithoutTestFramework();
        ScenarioCompilation.ThrowIfBroken(compilation, TestContext.Current.CancellationToken);
        var found = ImmutableArray.CreateBuilder<Diagnostic>();
        foreach (var analyzer in new DiagnosticAnalyzer[] { new StyleAnalyzer(), new RequireAsyncAnalyzer() })
        {
            found.AddRange(await AnalyzerRun.GetDiagnostics(compilation, analyzer, ct: TestContext.Current.CancellationToken));
        }

        return [.. found.Where(diagnostic => diagnostic.Id == diagnosticId)];
    }
}
