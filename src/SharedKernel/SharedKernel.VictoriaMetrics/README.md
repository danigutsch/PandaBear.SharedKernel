# SharedKernel.VictoriaMetrics

Read a named set of site-owned MetricsQL selectors and join the values with their source sample timestamps. Each observation uses the read-only instant query endpoint. Missing, ambiguous and non-finite samples have no value. The caller supplies its freshness thresholds and recovery policy.
