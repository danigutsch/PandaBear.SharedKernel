namespace SharedKernel.VictoriaMetrics;

/// <summary>A provisioned Grafana target and the MetricsQL expression it will send to the store.</summary>
/// <param name="Title">The displayed panel title.</param>
/// <param name="Expression">The original target expression, including dashboard variables.</param>
/// <param name="Resolved">The expression after replacing the declared variables and supported time macros.</param>
/// <param name="Unresolved">Remaining variable tokens that prevent this target from being queried.</param>
public sealed record GrafanaMetricQuery(string Title, string Expression, string Resolved, IReadOnlyList<string> Unresolved);
