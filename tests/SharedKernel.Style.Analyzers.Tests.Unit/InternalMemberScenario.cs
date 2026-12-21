using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Runs the SKSTYLE032 analyzer over one source file.</summary>
internal static class InternalMemberScenario
{
    /// <summary>Compiles the source and returns the SKSTYLE032 diagnostics.</summary>
    /// <param name="source">The C# source under test.</param>
    public static async Task<ImmutableArray<Diagnostic>> Analyze(string source)
    {
        var compilation = AnalyzerTestHarness.CreateCompilation("#nullable enable\n" + source);
        compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
            compilation.Options.SpecificDiagnosticOptions.SetItem("SKSTYLE032", ReportDiagnostic.Warn)));
        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();
        var diagnostics = await AnalyzerRun.GetDiagnostics(compilation, new StyleAnalyzer(), (ImmutableDictionary<string, string>?)null, TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(static diagnostic => diagnostic.Id == "SKSTYLE032")];
    }
}
