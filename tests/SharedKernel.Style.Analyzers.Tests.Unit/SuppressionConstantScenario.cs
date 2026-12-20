using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Builds sources and compilations for the SKSTYLE033 and SKSTYLE034 tests.</summary>
internal static class SuppressionConstantScenario
{
    /// <summary>Returns a method that carries the attribute, with the rule constants, an alias, and a class of reasons in scope.</summary>
    /// <param name="attribute">The attribute under test, with brackets.</param>
    public static string Source(string attribute) => $$"""
        using System.Diagnostics.CodeAnalysis;
        using SharedKernel.CodeAnalysis;
        using Suppress = System.Diagnostics.CodeAnalysis.SuppressMessageAttribute;

        public static class Why
        {
            public const string Category = "Design";
            public const string Rule = "CA1031";
            public const string Boundary = "The host logs every exception before it reaches this boundary.";
        }

        public static class Cleanup
        {
            {{attribute}}
            public static void Run() { }
        }
        """;

    /// <summary>Analyzes the source in a project that does not reference the assembly with the constants, in source order.</summary>
    /// <param name="diagnosticId">The rule to keep.</param>
    /// <param name="source">The C# source.</param>
    public static async Task<IReadOnlyList<Diagnostic>> AnalyzeWithoutConstants(string diagnosticId, string source)
    {
        var compilation = AnalyzerTestHarness.CreateCompilation(source);
        compilation = compilation.RemoveReferences(compilation.References.Where(static reference =>
            Path.GetFileName(reference.Display) == "SharedKernel.CodeAnalysis.dll"));
        var diagnostics = await AnalyzerRun.GetDiagnostics(
            compilation,
            new StyleAnalyzer(),
            AnalyzerConfigTextOptionsProvider.ForEveryFile(null),
            TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(diagnostic => diagnostic.Id == diagnosticId).OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start)];
    }
}
