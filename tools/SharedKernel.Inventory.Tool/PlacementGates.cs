namespace SharedKernel.Inventory.Tool;

/// <summary>The gates, applied top to bottom: the first one that answers wins. A physical pin, a replication direction and who can reboot which host unattended are settled before memory is ever consulted.</summary>
internal static class PlacementGates
{
    private delegate PlacementAdvice? Gate(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts);

    private static readonly Gate[] InOrder = [StoragePin, RadioPin, Replication, Essential, Transcode, Cpu, Appliance, Household];

    /// <summary>Decides the host of one service in one mode.</summary>
    /// <param name="service">The service name, for a refusal.</param>
    /// <param name="facts">The checked facts.</param>
    /// <param name="mode">The mode; only the transcode and household gates read it.</param>
    /// <param name="hosts">The host names that the gates answer with.</param>
    internal static PlacementAdvice Advise(string service, PlacementFacts facts, PlacementMode mode, PlacementHosts hosts)
    {
        foreach (var gate in InOrder)
        {
            if (gate(service, facts, mode == PlacementMode.Unconstrained, hosts) is { } advice)
            {
                return advice;
            }
        }

        return PlacementAdvice.Placed(hosts.General, "default");
    }

    private static PlacementAdvice? StoragePin(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts)
        => facts.Pin is not null && PlacementVocabulary.StoragePins.Contains(facts.Pin) ? PlacementAdvice.Placed(hosts.Storage, "pin:" + facts.Pin) : null;

    // The appliance runs add-ons and nothing else: it marks an installation unsupported and unhealthy when software outside its own ecosystem runs on
    // that host. No add-on is no host.
    private static PlacementAdvice? RadioPin(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts)
        => facts.Pin != PlacementVocabulary.UsbRadio ? null
            : facts.Addon is null
                ? PlacementAdvice.Refused($"{service}: pinned to the USB radio, which only the appliance holds, but no add-on exists for it - there is no deployable unit on that host")
                : PlacementAdvice.Placed(hosts.Appliance, "pin:usb_radio");

    private static PlacementAdvice? Replication(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts)
        => facts.ReplicationPrimary ? PlacementAdvice.Placed(hosts.Storage, "replication-direction") : null;

    private static PlacementAdvice? Essential(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts)
        => facts.Essential ? PlacementAdvice.Placed(hosts.Storage, "recoverability") : null;

    // Only memory keeps a transcoder off the storage host, so this is the gate that more memory reverses.
    private static PlacementAdvice? Transcode(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts)
        => facts.Pin == PlacementVocabulary.IgpuTranscode ? PlacementAdvice.Placed(unconstrained ? hosts.Storage : hosts.General, "ram:transcode") : null;

    // Sustained ML, OCR or transcoding without a hardware path belongs on the general host whatever memory says.
    private static PlacementAdvice? Cpu(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts)
        => facts.CpuHeavy ? PlacementAdvice.Placed(hosts.General, "cpu") : null;

    private static PlacementAdvice? Appliance(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts)
        => facts.Addon is not null && (facts.AutomationAdjacent || facts.Role == PlacementVocabulary.Secondary) ? PlacementAdvice.Placed(hosts.Appliance, "appliance") : null;

    // Light and used daily by the household: the host that boots unattended serves it once memory no longer forbids it. Not essential, so memory may
    // still decide it.
    private static PlacementAdvice? Household(string service, PlacementFacts facts, bool unconstrained, PlacementHosts hosts)
        => facts.HouseholdFacing ? PlacementAdvice.Placed(unconstrained ? hosts.Storage : hosts.General, "ram:household") : null;
}
