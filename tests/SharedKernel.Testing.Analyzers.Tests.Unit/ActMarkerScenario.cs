extern alias testingcodefixes;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Runs the SKTEST027 analyzer and code fix over one test method.</summary>
internal static class ActMarkerScenario
{
    private const string Id = "SKTEST027";

    /// <summary>Returns the SKTEST027 diagnostics of a class that holds the member.</summary>
    /// <param name="member">The method under test.</param>
    public static async Task<ImmutableArray<Diagnostic>> Analyze(string member)
    {
        var compilation = AnalyzerTestHarness.CreateCompilation(Source(member));
        compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
            compilation.Options.SpecificDiagnosticOptions.SetItem(Id, ReportDiagnostic.Warn)));
        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(compilation, AnalyzerConfigTextOptionsProvider.ForEveryFile(null));
        return [.. diagnostics.Where(static diagnostic => diagnostic.Id == Id)];
    }

    /// <summary>Returns the offered fixes and the document text after applying the single one, or the unchanged text when there is none.</summary>
    /// <param name="member">The method under test.</param>
    public static async Task<(int Offered, string Text)> Fix(string member)
    {
        var workspace = CodeFixTestWorkspace.Create(Source(member), includeDefaultUsings: true);
        var diagnostic = await workspace.CreateDocumentDiagnostic(Id, "Sample()");
        ImmutableArray<CodeAction> actions = [.. await workspace.GetCodeActions(new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider(), diagnostic)];
        if (actions.Length == 1)
        {
            await workspace.ApplyCodeAction(actions[0]);
        }

        return (actions.Length, await workspace.GetDocumentText());
    }

    private static string Source(string member) => $$"""
        public sealed class SampleTests
        {
            {{member}}

            private static int Load() => 1;

            private static void Check(int value) { }
        }

        public static class Assertions
        {
            public static void ShouldBe(this int value, int expected) { }
        }
        """;
}
