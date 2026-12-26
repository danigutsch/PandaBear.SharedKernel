namespace SharedKernel.Workstation;

/// <summary>How a Podman prune ended.</summary>
public enum PodmanPruneOutcome
{
    /// <summary>The engine is a local rootless one, and nothing was removed.</summary>
    Previewed = 0,

    /// <summary>Every declared kind was pruned.</summary>
    Pruned = 1,

    /// <summary>Nothing was removed, because the engine is not a local rootless one or could not be asked.</summary>
    Refused = 2,

    /// <summary>A prune failed. The kinds after it were not pruned.</summary>
    Failed = 3,
}
