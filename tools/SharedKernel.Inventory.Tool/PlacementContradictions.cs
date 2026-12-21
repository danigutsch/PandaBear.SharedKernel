namespace SharedKernel.Inventory.Tool;

/// <summary>Finds the facts that name different hosts at once, which gate order alone would otherwise resolve by leaving one of them unread.</summary>
internal static class PlacementContradictions
{
    /// <summary>Finds the first contradiction in a row of facts.</summary>
    /// <param name="service">The service.</param>
    /// <param name="facts">The facts, whose vocabulary has been checked.</param>
    /// <returns>The refusal, or <see langword="null"/> when no two facts name different hosts.</returns>
    public static string? Find(string service, PlacementFacts facts)
    {
        // WHY: an add-on puts a service on the appliance only when the facts also say it belongs there; a primary that merely has an add-on is not
        // decided by the appliance gate and may carry any other fact.
        var onAppliance = facts.Addon is not null && (facts.Addon == "appliance" || facts.AutomationAdjacent || facts.Role == PlacementVocabulary.Secondary);
        return CpuHeavy(service, facts, onAppliance) ?? Household(service, facts, onAppliance) ?? AddonAgainstPin(service, facts);
    }

    // The rule for the two facts that gate order could outrank: refuse a pair that names DIFFERENT hosts, because gate order alone would then decide
    // which fact goes unread. A pair that names the same host is redundant, not a contradiction.
    private static string? CpuHeavy(string service, PlacementFacts facts, bool onAppliance)
    {
        if (!facts.CpuHeavy)
        {
            return null;
        }

        List<string> clashing = [];
        AddWhen(clashing, facts.Essential, "essential");
        AddWhen(clashing, facts.ReplicationPrimary, "replication_primary");
        AddWhen(clashing, facts.Pin is not null, "pin");
        AddWhen(clashing, onAppliance, "addon on the appliance");
        return clashing.Count == 0 ? null
            : $"{service}: cpu_heavy cannot be combined with {PlacementText.List(clashing)} - those facts name a different host by themselves, so one of the two would go unread by gate order alone; split the CPU half into its own row";
    }

    private static string? Household(string service, PlacementFacts facts, bool onAppliance)
    {
        if (!facts.HouseholdFacing)
        {
            return null;
        }

        List<string> clashing = [];
        AddWhen(clashing, facts.Pin == PlacementVocabulary.UsbRadio, "pin usb_radio");
        AddWhen(clashing, onAppliance, "addon on the appliance");
        return clashing.Count == 0 ? null
            : $"{service}: household_facing cannot be combined with {PlacementText.List(clashing)} - those facts put it on the appliance, so the household fact would go unread by gate order alone";
    }

    private static string? AddonAgainstPin(string service, PlacementFacts facts)
        => facts.Addon is not null && facts.Pin is not null && PlacementVocabulary.StoragePins.Contains(facts.Pin)
            ? $"{service}: pin '{facts.Pin}' and an add-on contradict each other - the appliance serves no pool_data, storage_local or storage_address pin"
            : null;

    private static void AddWhen(List<string> names, bool condition, string name)
    {
        if (condition)
        {
            names.Add(name);
        }
    }
}
