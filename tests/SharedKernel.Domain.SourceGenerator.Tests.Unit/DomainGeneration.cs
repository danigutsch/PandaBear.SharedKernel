using Microsoft.CodeAnalysis;
using SharedHarness = SharedKernel.Testing.Roslyn.GeneratorTestHarness;

namespace SharedKernel.Domain.SourceGenerator.Tests.Unit;

/// <summary>What one domain generator run over a test compilation produced.</summary>
/// <param name="RunResult">The generator driver run result.</param>
/// <param name="OutputCompilation">The input compilation together with the generated sources.</param>
internal sealed record DomainGeneration(GeneratorDriverRunResult RunResult, Compilation OutputCompilation)
{
    /// <summary>Returns the text of one generated file; throws when it was not generated.</summary>
    /// <param name="hintName">The hint name of the generated file.</param>
    public string Source(string hintName) => SharedHarness.GetGeneratedSource(RunResult, hintName);
}
