namespace SharedKernel.InfrastructureInventory;

/// <summary>Describes independently produced evidence for a group of periodically populated archives.</summary>
/// <param name="Name">Site-owned identifier for the archive producer.</param>
/// <param name="Step">Native instant-query lookback.</param>
/// <param name="MaxAgeSeconds">Largest acceptable age of the last successful production run.</param>
/// <param name="Age">MetricsQL expression returning seconds since the last successful run.</param>
/// <param name="Count">MetricsQL expression returning the archived item count.</param>
/// <param name="Unfinished">Optional expression that is positive when a later attempt did not finish.</param>
/// <param name="Roster">Declaration naming the enabled archives.</param>
public sealed record ArchiveMetricSource(string Name, string Step, int MaxAgeSeconds, string Age, string Count,
    string? Unfinished, ArchiveMetricRoster Roster);
