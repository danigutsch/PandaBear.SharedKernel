using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Compiles test source for the integration event suffix rule (SKSTYLE022) and returns only that rule's diagnostics.</summary>
internal static class IntegrationEventSuffixScenario
{
    /// <summary>Source of the <c>IIntegrationEvent</c> contract, declared with the metadata name the rule looks up.</summary>
    public const string Contract = """
        namespace SharedKernel.Messaging.IntegrationEvents
        {
            public interface IIntegrationEvent;
        }

        """;

    /// <summary>Compiles the source, failing on compile errors, with the rule set to the given severity; <see cref="ReportDiagnostic.Default"/> leaves the rule as shipped.</summary>
    /// <param name="source">The C# source to compile.</param>
    /// <param name="severity">The severity configured for SKSTYLE022.</param>
    public static CSharpCompilation CreateCompilation(string source, ReportDiagnostic severity = ReportDiagnostic.Warn)
    {
        var compilation = AnalyzerTestHarness.CreateCompilation(source);
        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return severity == ReportDiagnostic.Default
            ? compilation
            : compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
                new Dictionary<string, ReportDiagnostic> { [StyleDiagnosticIds.IntegrationEventSuffix] = severity }));
    }

    /// <summary>Runs the style analyzer over the compilation and returns the SKSTYLE022 diagnostics.</summary>
    /// <param name="compilation">The compilation to analyze.</param>
    public static async Task<ImmutableArray<Diagnostic>> GetDiagnostics(Compilation compilation)
    {
        var diagnostics = await compilation.WithAnalyzers([new StyleAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
        return [.. diagnostics.Where(static candidate => candidate.Id == StyleDiagnosticIds.IntegrationEventSuffix)];
    }
}
