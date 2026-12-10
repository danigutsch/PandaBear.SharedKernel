namespace SharedKernel.Inventory.Tool;

/// <summary>Matches every declared disk to exactly one observed disk and compares the declared facts.</summary>
internal static class PoolPlanDisks
{
    /// <summary>Resolves the declared vdevs against the observed disks.</summary>
    /// <exception cref="FormatException">A disk is unobserved, differs from its declared facts, is shared or holds system data.</exception>
    internal static IReadOnlyList<PoolPlanPlacement> Resolve(PoolPlanInput input)
    {
        var placements = input.Vdevs.Select(vdev => new PoolPlanPlacement(vdev.Section, vdev.Type, vdev.Members.Select(member => Match(input, member)).ToArray())).ToArray();
        var serials = placements.SelectMany(placement => placement.Disks).Select(disk => disk.Serial);
        foreach (var serial in serials.Where(serial => input.Disks.Count(disk => disk.Serial == serial) != 1))
        {
            throw new FormatException("More than one observed disk reports the serial of a declared disk.");
        }

        return placements;
    }

    private static PoolPlanDisk Match(PoolPlanInput input, PoolPlanMember member)
    {
        var disk = input.Disks.FirstOrDefault(candidate => candidate.Id == member.Id)
            ?? throw new FormatException($"The declared disk '{member.Id}' was not observed.");
        Require(member.Id, "serial", member.Serial, disk.Serial);
        Require(member.Id, "model", member.Model, disk.Model);
        Require(member.Id, "device", member.Device, disk.Device);
        Require(member.Id, "subsystem", member.Subsystem, disk.Subsystem);
        return disk.System ? throw new FormatException($"The declared disk '{member.Id}' holds system data.") : disk;
    }

    private static void Require(string id, string fact, string? expected, string? observed)
    {
        if (expected is not null && expected != observed)
        {
            throw new FormatException($"The declared disk '{id}' expects another {fact} than the observed disk reports.");
        }
    }
}
