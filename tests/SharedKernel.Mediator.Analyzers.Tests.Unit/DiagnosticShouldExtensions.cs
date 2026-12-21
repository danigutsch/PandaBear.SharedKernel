using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SharedKernel.DiagnosticAssertions;

/// <summary>Assertions on the diagnostics an analyzer reported, linked into every analyzer test project that uses them.</summary>
internal static class DiagnosticShouldExtensions
{
    /// <summary>Requires at least one diagnostic with the identifier.</summary>
    /// <param name="diagnostics">The reported diagnostics.</param>
    /// <param name="diagnosticId">The expected identifier.</param>
    public static void ShouldReport(this ImmutableArray<Diagnostic> diagnostics, string diagnosticId) =>
        diagnostics.ShouldContain(
            diagnostic => diagnostic.Id == diagnosticId,
            $"Expected {diagnosticId} to be reported. {Describe(diagnostics)}");

    /// <summary>Requires that no diagnostic has the identifier; other diagnostics are allowed.</summary>
    /// <param name="diagnostics">The reported diagnostics.</param>
    /// <param name="diagnosticId">The identifier that must be absent.</param>
    public static void ShouldNotReport(this ImmutableArray<Diagnostic> diagnostics, string diagnosticId) =>
        diagnostics.ShouldNotContain(
            diagnostic => diagnostic.Id == diagnosticId,
            $"Expected {diagnosticId} not to be reported. {Describe(diagnostics)}");

    /// <summary>Requires exactly one diagnostic with the identifier, among any others, and returns it.</summary>
    /// <param name="diagnostics">The reported diagnostics.</param>
    /// <param name="diagnosticId">The expected identifier.</param>
    public static Diagnostic ShouldReportOnce(this ImmutableArray<Diagnostic> diagnostics, string diagnosticId) =>
        diagnostics.ShouldHaveSingleItem(
            diagnostic => diagnostic.Id == diagnosticId,
            $"Expected {diagnosticId} to be reported once. {Describe(diagnostics)}");

    /// <summary>Requires that the only diagnostic has the identifier, and returns it.</summary>
    /// <param name="diagnostics">The reported diagnostics.</param>
    /// <param name="diagnosticId">The expected identifier.</param>
    public static Diagnostic ShouldReportOnly(this ImmutableArray<Diagnostic> diagnostics, string diagnosticId)
    {
        var diagnostic = diagnostics.ShouldHaveSingleItem($"Expected only {diagnosticId}. {Describe(diagnostics)}");
        diagnostic.Id.ShouldBe(diagnosticId);
        return diagnostic;
    }

    private static string Describe(ImmutableArray<Diagnostic> diagnostics) =>
        diagnostics.IsEmpty
            ? "Nothing was reported."
            : $"Reported: {string.Join("; ", diagnostics.Select(static diagnostic => diagnostic.ToString()))}";
}
