namespace SharedKernel.DevContainers;

/// <summary>Independent caller floors and optional Linux pressure policy.</summary>
/// <param name="MinimumHostMemoryBytes">Minimum host MemAvailable.</param>
/// <param name="MinimumScratchBytes">Minimum free bytes in the selected filesystem.</param>
/// <param name="MinimumCgroupHeadroomBytes">Optional remaining headroom required under a visible finite memory cap.</param>
public sealed record ResourceBudgetLimits(long MinimumHostMemoryBytes, long MinimumScratchBytes, long? MinimumCgroupHeadroomBytes = null)
{
    /// <summary>Gets the optional maximum Linux memory pressure average.</summary>
    public decimal? MaximumMemoryPressurePercent { get; init; }
    /// <summary>Gets the number of consecutive samples above the maximum needed to stop.</summary>
    public int ConsecutivePressureSamples { get; init; } = 2;
    /// <summary>Gets whether tmpfs and ramfs are forbidden for scratch.</summary>
    public bool RejectMemoryBackedScratch { get; init; }
}
