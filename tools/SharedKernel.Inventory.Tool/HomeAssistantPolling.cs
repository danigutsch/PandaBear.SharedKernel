namespace SharedKernel.Inventory.Tool;

/// <summary>How often and for how long the tool waits for an appliance that restarts.</summary>
/// <param name="Interval">Pause between two probes.</param>
/// <param name="Timeout">Longest wait for the appliance to stop answering, and again for it to answer; a slower appliance is a finding, not something to wait out silently.</param>
internal sealed record HomeAssistantPolling(TimeSpan Interval, TimeSpan Timeout)
{
    /// <summary>One second between probes and three minutes in all.</summary>
    internal static HomeAssistantPolling Default { get; } = new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(180));
}
