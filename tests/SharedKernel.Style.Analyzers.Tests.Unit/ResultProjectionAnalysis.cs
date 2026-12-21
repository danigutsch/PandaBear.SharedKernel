using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>What the analyzer reported for one source: the projection diagnostics and any failure of the analyzer itself.</summary>
/// <param name="Projections">The diagnostics of the projection rule.</param>
/// <param name="AnalyzerFailures">The AD0001 diagnostics the compiler reports when an analyzer throws.</param>
internal sealed record ResultProjectionAnalysis(ImmutableArray<Diagnostic> Projections, ImmutableArray<Diagnostic> AnalyzerFailures)
{
    /// <summary>Verifies that the analyzer ran without failing and reported no projection.</summary>
    public void ShouldReportNothing()
    {
        AnalyzerFailures.ShouldBeEmpty();
        Projections.ShouldBeEmpty();
    }

    /// <summary>Verifies that the analyzer ran without failing and reported exactly one projection.</summary>
    /// <returns>The reported diagnostic.</returns>
    public Diagnostic ShouldReportOne()
    {
        AnalyzerFailures.ShouldBeEmpty();
        return Projections.ShouldHaveSingleItem();
    }

    /// <summary>Verifies that the analyzer ran without failing and reported <paramref name="count"/> projections.</summary>
    /// <param name="count">The number of projections expected.</param>
    public void ShouldReportCount(int count)
    {
        AnalyzerFailures.ShouldBeEmpty();
        Projections.Length.ShouldBe(count);
    }
}
