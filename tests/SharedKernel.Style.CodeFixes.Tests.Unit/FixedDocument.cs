using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>The main document after a code fix was applied, with what the compiler and the analyzer report for it.</summary>
/// <param name="Text">The text of the main document.</param>
/// <param name="CompilationDiagnostics">The compiler diagnostics of the changed project.</param>
/// <param name="SeverityThatFails">The lowest compiler severity the fix must not leave behind.</param>
/// <param name="StillReported">The diagnostics the analyzer still reports for the code the fix changed.</param>
internal sealed record FixedDocument(
    string Text,
    IReadOnlyList<Diagnostic> CompilationDiagnostics,
    DiagnosticSeverity SeverityThatFails,
    IReadOnlyList<Diagnostic> StillReported)
{
    /// <summary>Verifies that the changed project compiles cleanly and the analyzer no longer reports the fixed code.</summary>
    public void ShouldBeResolved()
    {
        CompilationDiagnostics.Where(diagnostic => diagnostic.Severity >= SeverityThatFails).ShouldBeEmpty();
        StillReported.ShouldBeEmpty();
    }

    /// <summary>Verifies that the fix is resolved and the document text contains <paramref name="expected"/>.</summary>
    /// <param name="expected">The text the fixed document contains.</param>
    public void ShouldBeResolvedAndContain(string expected)
    {
        ShouldBeResolved();
        Text.ShouldContain(expected, StringComparison.Ordinal);
    }
}
