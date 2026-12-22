using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Blazor.Analyzers.Tests.Unit;

/// <summary>Assertions on the diagnostics of the Blazor analyzer.</summary>
internal static class DiagnosticsShouldExtensions
{
    /// <summary>Asserts that one diagnostic with the id was reported, on a line that holds the text.</summary>
    /// <param name="diagnostics">The reported diagnostics.</param>
    /// <param name="id">The expected id.</param>
    /// <param name="line">Text of the reported source line.</param>
    /// <returns>The diagnostic.</returns>
    public static Diagnostic ShouldReportOnly(this ImmutableArray<Diagnostic> diagnostics, string id, string line)
    {
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe(id);
        AnalyzerTestHarness.GetReportedLine(diagnostic).ShouldContain(line, StringComparison.Ordinal);
        return diagnostic;
    }
}
