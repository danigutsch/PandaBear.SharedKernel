using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>What a code action offered and what the workspace holds after it was applied.</summary>
/// <param name="Title">The title of the code action.</param>
/// <param name="EquivalenceKey">The equivalence key of the code action.</param>
/// <param name="Text">The text of the main document.</param>
/// <param name="OtherDocumentText">The text of the second document, or <see langword="null"/> when the scenario has none.</param>
/// <param name="CompilationDiagnostics">The compiler diagnostics of the changed project.</param>
/// <param name="Solution">The changed solution.</param>
internal sealed record AppliedStyleFix(
    string Title,
    string? EquivalenceKey,
    string Text,
    string? OtherDocumentText,
    IReadOnlyList<Diagnostic> CompilationDiagnostics,
    Solution Solution)
{
    /// <summary>Verifies that the changed project has no compiler errors.</summary>
    public void ShouldCompileWithoutErrors() =>
        CompilationDiagnostics.ShouldNotContain(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    /// <summary>Verifies that the changed project has no compiler warnings or errors.</summary>
    public void ShouldCompileWithoutWarnings() =>
        CompilationDiagnostics.ShouldNotContain(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
}
