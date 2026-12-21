using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Runs the SKSTYLE035 analyzer over one source file.</summary>
internal static class AwaitMemberAccessScenario
{
    /// <summary>Compiles the method body and returns the SKSTYLE035 diagnostics.</summary>
    /// <param name="statements">The statements of an async method.</param>
    public static async Task<ImmutableArray<Diagnostic>> Analyze(string statements)
    {
        var compilation = AnalyzerTestHarness.CreateCompilation($$"""
            #nullable enable
            class C
            {
                System.Threading.Tasks.Task<string> Read() => System.Threading.Tasks.Task.FromResult("a");

                System.Threading.Tasks.Task<string?> Find() => System.Threading.Tasks.Task.FromResult<string?>(null);

                System.Threading.Tasks.Task<object> Load() => System.Threading.Tasks.Task.FromResult<object>("a");

                async System.Threading.Tasks.Task M()
                {
                    {{statements}}
                }
            }
            """);
        compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
            compilation.Options.SpecificDiagnosticOptions.SetItem("SKSTYLE035", ReportDiagnostic.Warn)));
        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();
        var diagnostics = await AnalyzerRun.GetDiagnostics(compilation, new StyleAnalyzer(), (ImmutableDictionary<string, string>?)null, TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(static diagnostic => diagnostic.Id == "SKSTYLE035")];
    }
}
