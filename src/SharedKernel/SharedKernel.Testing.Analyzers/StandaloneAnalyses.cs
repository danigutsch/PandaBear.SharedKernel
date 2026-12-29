using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Testing.Analyzers;

/// <summary>The rules of <see cref="TestingAnalyzer"/> that share nothing with its other rules, each in a type of its own.</summary>
internal static class StandaloneAnalyses
{
    /// <summary>The descriptors of the rules.</summary>
    internal static readonly ImmutableArray<DiagnosticDescriptor> Rules =
        [UnconditionalSkipAnalysis.Rule, FixedDurationDelayAnalysis.Rule, EnvironmentVariableAnalysis.Rule, SharedCryptographyAnalysis.Rule];

    /// <summary>Registers the rules for a compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        UnconditionalSkipAnalysis.Initialize(context);
        FixedDurationDelayAnalysis.Initialize(context);
        EnvironmentVariableAnalysis.Initialize(context);
        SharedCryptographyAnalysis.Initialize(context);
    }
}
