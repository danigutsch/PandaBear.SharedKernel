# SharedKernel.VictoriaMetrics

Read a named set of site-owned MetricsQL selectors and join the values with their source sample timestamps. Each observation uses the read-only instant query endpoint. Missing, ambiguous and non-finite samples have no value. The caller supplies its freshness thresholds and recovery policy.

`MetricAssessmentPolicy.Evaluate` applies a site's freshness window, admissible value domains and thresholds to the native readings at a supplied time. An absent, stale or invalid required sample makes the overall health unknown. Callers can report the status of each required signal independently.
