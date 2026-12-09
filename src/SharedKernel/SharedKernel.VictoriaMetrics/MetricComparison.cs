namespace SharedKernel.VictoriaMetrics;

/// <summary>Defines the healthy side of a site's threshold.</summary>
public enum MetricComparison
{
    /// <summary>The measurement must equal the threshold.</summary>
    Equal,

    /// <summary>The measurement must be strictly less than the threshold.</summary>
    Below,

    /// <summary>The measurement must equal or exceed the threshold.</summary>
    AtLeast
}
