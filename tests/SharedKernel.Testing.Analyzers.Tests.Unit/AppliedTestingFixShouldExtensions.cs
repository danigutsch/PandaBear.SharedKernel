using Microsoft.CodeAnalysis;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Assertions on the result of a testing code fix.</summary>
internal static class AppliedTestingFixShouldExtensions
{
    /// <summary>Asserts that the updated text holds the new fragment and no longer the old one.</summary>
    /// <param name="fix">The applied fix.</param>
    /// <param name="removed">The text that must be gone.</param>
    /// <param name="inserted">The text that must be present.</param>
    public static void ShouldReplace(this AppliedTestingFix fix, string removed, string inserted)
    {
        fix.UpdatedText.ShouldContain(inserted, StringComparison.Ordinal);
        fix.UpdatedText.ShouldNotContain(removed, StringComparison.Ordinal);
    }

    /// <summary>Asserts that the updated main document compiles on its own without errors.</summary>
    /// <param name="fix">The applied fix.</param>
    public static void ShouldCompileWithoutErrors(this AppliedTestingFix fix) =>
        AnalyzerTestHarness.CreateCompilation(fix.UpdatedText).GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();

    /// <summary>Asserts that the analyzer no longer reports any of the identifiers on the updated main document.</summary>
    /// <param name="fix">The applied fix.</param>
    /// <param name="diagnosticIds">The identifiers that must be gone.</param>
    public static async Task ShouldNoLongerReport(this AppliedTestingFix fix, params string[] diagnosticIds)
    {
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(fix.UpdatedText).ConfigureAwait(false);
        diagnostics.ShouldNotContain(diagnostic => diagnosticIds.Contains(diagnostic.Id));
    }

    /// <summary>Asserts that the only project of the workspace compiles without warnings or errors.</summary>
    /// <param name="fix">The applied fix.</param>
    public static async Task ShouldCompileWithoutWarnings(this AppliedTestingFix fix)
    {
        var compilation = await fix.Workspace.Workspace.CurrentSolution.Projects.ShouldHaveSingleItem()
            .GetCompilationAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
        compilation.ShouldNotBeNull().GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)
            .ShouldBeEmpty();
    }

    /// <summary>Asserts that the justification placeholder was added above the collection definition.</summary>
    /// <param name="fix">The applied fix.</param>
    public static void ShouldAddSerialJustification(this AppliedTestingFix fix)
    {
        fix.UpdatedText.ShouldContain("[global::SharedKernel.Testing.SerialTestJustification(\"TODO: explain why this collection must run serially.\")]", StringComparison.Ordinal);
        var justificationPrecedesCollectionDefinition = fix.UpdatedText.IndexOf("SerialTestJustification", StringComparison.Ordinal) <
            fix.UpdatedText.IndexOf("CollectionDefinition", StringComparison.Ordinal);
        justificationPrecedesCollectionDefinition.ShouldBeTrue("Expected serial justification to be inserted before the collection definition.");
    }
}
