using Microsoft.CodeAnalysis;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Runs the mediator generator over source that can use <see cref="RuleExemptionAttribute"/>.</summary>
internal static class GeneratorRuleExemptionScenario
{
    /// <summary>Compiles the source with the exemption attribute referenced, fails on compile errors, and returns the generator diagnostics.</summary>
    /// <param name="source">The C# source, which gets the default usings.</param>
    public static System.Collections.Immutable.ImmutableArray<Diagnostic> Diagnostics(string source)
    {
        var compilation = GeneratorTestHarness.CreateCompilation(
            source,
            additionalReferences: [MetadataReference.CreateFromFile(typeof(RuleExemptionAttribute).Assembly.Location)]);
        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();
        return GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;
    }
}
