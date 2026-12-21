using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SharedKernel.Messaging.IntegrationEvents.SourceGenerator.Tests.Unit;

/// <summary>What one generator run over a test compilation produced.</summary>
/// <param name="RunResult">The generator driver run result.</param>
/// <param name="OutputCompilation">The input compilation together with the generated sources.</param>
internal sealed record IntegrationGeneration(GeneratorDriverRunResult RunResult, CSharpCompilation OutputCompilation)
{
    /// <summary>Gets the text of the integration event generator's source; throws when it was not generated.</summary>
    public string GeneratedSource =>
        Testing.Roslyn.GeneratorTestHarness.GetGeneratedSource(RunResult, GeneratorTestHarness.GeneratedHintName);

    /// <summary>Returns the generator diagnostics that have the id.</summary>
    /// <param name="id">The diagnostic id.</param>
    public Diagnostic[] Diagnostics(string id) =>
        [.. RunResult.Diagnostics.Where(diagnostic => string.Equals(diagnostic.Id, id, StringComparison.Ordinal))];
}
