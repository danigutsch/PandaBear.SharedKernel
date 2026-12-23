using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Compiles test source for the inline comment rule (SKSTYLE031) and returns only that rule's diagnostics.</summary>
internal static class InlineCommentScenario
{
    /// <summary>Wraps a member in a static class.</summary>
    /// <param name="member">The member declaration without its modifiers.</param>
    public static string Source(string member) => $$"""
        public static class Counter
        {
            public static {{member}}
        }
        """;

    /// <summary>Compiles the source, fails on compile errors, and returns the SKSTYLE031 diagnostics.</summary>
    /// <param name="source">The C# source, which gets the default usings.</param>
    /// <param name="options">The <c>.editorconfig</c> options, or null for none.</param>
    /// <param name="severity">The severity configured for SKSTYLE031; <see cref="ReportDiagnostic.Default"/> leaves the rule as shipped.</param>
    /// <param name="path">The file path given to the syntax tree.</param>
    /// <param name="program">Whether the source is a program with top-level statements, compiled as written, without the default usings.</param>
    public static async Task<ImmutableArray<Diagnostic>> Analyze(
        string source,
        ImmutableDictionary<string, string>? options = null,
        ReportDiagnostic severity = ReportDiagnostic.Warn,
        string path = "TestSource.cs",
        bool program = false)
    {
        var compilation = program
            ? Testing.Roslyn.AnalyzerTestHarness.CreateCompilation(source, string.Empty, path: path)
                .WithOptions(new CSharpCompilationOptions(OutputKind.ConsoleApplication))
            : AnalyzerTestHarness.CreateCompilation(source, path: path);
        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();
        if (severity != ReportDiagnostic.Default)
        {
            compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
                new Dictionary<string, ReportDiagnostic> { [StyleDiagnosticIds.InlineComment] = severity }));
        }

        var diagnostics = await AnalyzerRun.GetDiagnostics(
            compilation, new StyleAnalyzer(), AnalyzerConfigTextOptionsProvider.ForEveryFile(options), TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(static diagnostic => diagnostic.Id == StyleDiagnosticIds.InlineComment)];
    }
}
