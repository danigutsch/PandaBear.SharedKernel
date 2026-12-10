using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads what the appliance reported and refuses an observation that contradicts itself.</summary>
internal static class PoolPlanObservations
{
    /// <summary>Reads the disks and requires each identifier and device name to occur once.</summary>
    /// <exception cref="FormatException">A disk is malformed or repeated.</exception>
    internal static IReadOnlyList<PoolPlanDisk> Disks(JsonObject document)
    {
        var disks = PoolPlanFields.List(document, "disks", "The input").Select(Disk).ToArray();
        RequireUnique(disks.Select(disk => disk.Id), "disk identifier");
        RequireUnique(disks.Select(disk => disk.Device), "disk device");
        return disks;
    }

    /// <summary>Reads the imported pools and requires every pool name, GUID and device to occur once.</summary>
    /// <exception cref="FormatException">A pool is malformed, repeated or shares a device with another pool.</exception>
    internal static IReadOnlyList<PoolPlanLivePool> Live(JsonObject document)
    {
        var pools = PoolPlanFields.List(document, "pools", "The input").Select(LivePool).ToArray();
        RequireUnique(pools.Select(pool => pool.Name), "pool name");
        RequireUnique(pools.Select(pool => pool.Guid), "pool GUID");
        RequireUnique(pools.SelectMany(pool => pool.Vdevs).SelectMany(vdev => vdev.Devices), "pool member device");
        return pools;
    }

    /// <summary>Reads the importable pools and requires every name and GUID pair to occur once.</summary>
    /// <exception cref="FormatException">A pool is malformed or repeated.</exception>
    internal static IReadOnlyList<PoolPlanImportable> Importable(JsonObject document)
    {
        var pools = PoolPlanFields.List(document, "importable", "The input").Select(Candidate).ToArray();
        RequireUnique(pools.Select(pool => $"{pool.Name}\n{pool.Guid}"), "importable pool");
        return pools;
    }

    private static PoolPlanDisk Disk(JsonNode? node)
    {
        var disk = PoolPlanFields.Record(node, "An observed disk", ["id", "device", "serial", "system", "pool"], ["model", "subsystem"]);
        return new PoolPlanDisk(
            PoolPlanFields.Text(disk, "id", "An observed disk"),
            PoolPlanFields.Device(PoolPlanFields.Text(disk, "device", "An observed disk"), "An observed disk"),
            PoolPlanFields.Text(disk, "serial", "An observed disk"),
            PoolPlanFields.OptionalText(disk, "model", "An observed disk"),
            PoolPlanFields.OptionalText(disk, "subsystem", "An observed disk"),
            PoolPlanFields.Flag(disk, "system", "An observed disk"),
            PoolPlanFields.OptionalText(disk, "pool", "An observed disk"));
    }

    private static PoolPlanLivePool LivePool(JsonNode? node)
    {
        var pool = PoolPlanFields.Record(node, "An imported pool", ["name", "guid", "vdevs"], []);
        var vdevs = PolicyNodes.Object(pool["vdevs"], "The vdevs of an imported pool");
        var members = new List<PoolPlanLiveVdev>();
        foreach (var section in vdevs.Select(pair => pair.Key))
        {
            if (!PoolPlanTopologyRules.Sections.Contains(section, StringComparer.Ordinal))
            {
                throw new FormatException($"An imported pool has the unsupported class '{section}'.");
            }

            members.AddRange(PolicyNodes.Array(vdevs[section], $"The '{section}' class").Select(vdev => LiveVdev(section, vdev)));
        }

        return new PoolPlanLivePool(PoolPlanFields.Text(pool, "name", "An imported pool"), PoolPlanFields.RequiredGuid(pool, "guid", "An imported pool"), members);
    }

    private static PoolPlanLiveVdev LiveVdev(string section, JsonNode? node)
    {
        var vdev = PoolPlanFields.Record(node, "An imported vdev", ["type", "disks"], []);
        var type = PoolPlanFields.Text(vdev, "type", "An imported vdev");
        PoolPlanTopologyRules.RequireType(section, type);
        return new PoolPlanLiveVdev(section, type, PoolPlanFields.Devices(vdev, "disks", "An imported vdev"));
    }

    private static PoolPlanImportable Candidate(JsonNode? node)
    {
        var pool = PoolPlanFields.Record(node, "An importable pool", ["name", "guid", "disks"], []);
        return new PoolPlanImportable(
            PoolPlanFields.Text(pool, "name", "An importable pool"),
            PoolPlanFields.RequiredGuid(pool, "guid", "An importable pool"),
            PoolPlanFields.Devices(pool, "disks", "An importable pool"));
    }

    private static void RequireUnique(IEnumerable<string> values, string what)
    {
        var items = values.ToArray();
        if (items.Distinct(StringComparer.Ordinal).Count() != items.Length)
        {
            throw new FormatException($"The observation lists the same {what} more than once.");
        }
    }
}
