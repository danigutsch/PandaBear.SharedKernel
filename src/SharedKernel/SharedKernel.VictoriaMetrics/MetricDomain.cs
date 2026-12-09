namespace SharedKernel.VictoriaMetrics;

/// <summary>Defines which finite measurements are meaningful for a site signal.</summary>
public enum MetricDomain
{
    /// <summary>Any finite measurement.</summary>
    Finite,

    /// <summary>A measurement at or above zero.</summary>
    Nonnegative,

    /// <summary>A measurement of exactly zero or one.</summary>
    Binary
}
