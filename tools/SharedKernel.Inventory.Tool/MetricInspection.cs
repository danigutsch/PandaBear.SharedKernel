using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>One operator view and the fixed native read that supplies its evidence.</summary>
/// <param name="View">Operator view name.</param>
/// <param name="Query">The native GET supplying the view, when network input is required.</param>
/// <param name="Filter">Name filter or cardinality focus label.</param>
/// <param name="DefaultWindow">Whether an empty result uses the default instant staleness window.</param>
/// <param name="Subject">The operator-provided expression or selector for refusal diagnostics.</param>
internal sealed record MetricInspection(string View, MetricQuery? Query = null, string? Filter = null, bool DefaultWindow = false, string? Subject = null);
