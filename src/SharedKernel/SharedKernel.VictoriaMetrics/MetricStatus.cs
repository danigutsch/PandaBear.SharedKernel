namespace SharedKernel.VictoriaMetrics;

/// <summary>Describes the available evidence for a site's health rule.</summary>
public enum MetricStatus
{
    /// <summary>Evidence is absent, ambiguous, stale or outside the tolerated future interval.</summary>
    Unknown,

    /// <summary>The fresh measurement is outside its declared domain.</summary>
    Invalid,

    /// <summary>The fresh measurement is admissible and fails the health threshold.</summary>
    Unhealthy,

    /// <summary>The fresh measurement meets the health rule.</summary>
    Healthy
}
