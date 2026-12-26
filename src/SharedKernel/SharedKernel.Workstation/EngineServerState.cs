namespace SharedKernel.Workstation;

/// <summary>What <see cref="EngineServerStep"/> found on the host.</summary>
/// <param name="InstalledUnit">The installed unit, or <see langword="null"/>.</param>
/// <param name="Revision">What the running service must have been started with.</param>
/// <param name="NeedsRestart">Whether the service must be started again.</param>
/// <param name="IsSocketRunning">Whether the socket unit is enabled and active.</param>
/// <param name="IsSocketPresent">Whether the socket exists.</param>
internal sealed record EngineServerState(string? InstalledUnit, string Revision, bool NeedsRestart, bool IsSocketRunning, bool IsSocketPresent)
{
    /// <summary>Gets whether nothing is to be done.</summary>
    public bool IsCurrent => !NeedsRestart && IsSocketRunning && IsSocketPresent;
}
