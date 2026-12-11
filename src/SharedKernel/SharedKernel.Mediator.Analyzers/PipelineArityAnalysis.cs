using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Analyzers;

namespace SharedKernel.Mediator.Analyzers;

/// <summary>
/// Reports a pipeline behavior whose type parameters are neither none nor a request and a response (SKMED020), once per type,
/// unless the type carries a <c>RuleExemption</c> from the rule with a reason.
/// </summary>
/// <param name="pipelineInterface">The request pipeline behavior interface.</param>
/// <param name="streamPipelineInterface">The stream pipeline behavior interface.</param>
internal sealed class PipelineArityAnalysis(INamedTypeSymbol pipelineInterface, INamedTypeSymbol streamPipelineInterface)
{
    private readonly ConcurrentDictionary<string, Diagnostic> _reported = new(StringComparer.Ordinal);

    /// <summary>Reports the type when it is a pipeline behavior with an arity the generator cannot close.</summary>
    /// <param name="context">The symbol analysis context.</param>
    /// <param name="type">The concrete named type.</param>
    public void Analyze(SymbolAnalysisContext context, INamedTypeSymbol type)
    {
        if (type.TypeParameters.Length is 0 or 2
            || !type.AllInterfaces.Any(candidate =>
                SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, pipelineInterface)
                || SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, streamPipelineInterface))
            || RuleExemptions.Exempts(type, MediatorDiagnosticIds.InvalidPipelineGenericArity))
        {
            return;
        }

        var name = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var diagnostic = Diagnostic.Create(
            MediatorAnalyzerDescriptors.InvalidPipelineGenericArity,
            type.Locations.FirstOrDefault(static candidate => candidate.IsInSource) ?? type.Locations.FirstOrDefault() ?? Location.None,
            name,
            type.TypeParameters.Length);
        if (_reported.TryAdd(name, diagnostic))
        {
            context.ReportDiagnostic(diagnostic);
        }
    }
}
