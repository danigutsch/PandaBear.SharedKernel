using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SharedKernel.AuditTrail.SourceGenerator.Tests.Unit;

/// <summary>
/// Captures the outcome of one AuditTrailMappingGenerator run.
/// </summary>
/// <param name="RunResult">The raw generator driver result.</param>
/// <param name="OutputCompilation">The compilation updated with the generated sources.</param>
/// <param name="Diagnostics">The diagnostics reported by the generator run.</param>
internal sealed record AuditTrailGeneratorRun(
    GeneratorDriverRunResult RunResult,
    CSharpCompilation OutputCompilation,
    ImmutableArray<Diagnostic> Diagnostics);
