namespace SharedKernel.InfrastructureInventory;

/// <summary>Identifies the evaluator's mounted rule directory and independent liveness query.</summary>
/// <param name="Directory">Path to the native rule files relative to the site's root.</param>
/// <param name="EvaluatorQuery">Instant expression that yields one when the site's evaluator is healthy.</param>
public sealed record MetricRuleSource(string Directory, string EvaluatorQuery);
