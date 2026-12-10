using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declared topology of the pool.</summary>
internal static class PoolPlanDeclaration
{
    /// <summary>Reads every vdev in a fixed class order and refuses a disk that appears twice.</summary>
    /// <exception cref="FormatException">The topology is incomplete, unknown or uses a disk twice.</exception>
    internal static IReadOnlyList<PoolPlanVdev> Read(JsonNode? node)
    {
        var topology = PoolPlanFields.Record(node, "The topology", ["data"], PoolPlanTopologyRules.Sections[1..]);
        var vdevs = new List<PoolPlanVdev>();
        foreach (var section in PoolPlanTopologyRules.Sections.Where(topology.ContainsKey))
        {
            foreach (var vdev in PolicyNodes.Array(topology[section], $"The '{section}' class"))
            {
                vdevs.Add(Vdev(section, vdev));
            }
        }

        if (!vdevs.Any(vdev => vdev.Section == "data"))
        {
            throw new FormatException("The topology needs at least one 'data' vdev.");
        }

        var ids = vdevs.SelectMany(vdev => vdev.Members).Select(member => member.Id).ToArray();
        return ids.Distinct(StringComparer.Ordinal).Count() == ids.Length ? vdevs : throw new FormatException("A disk appears more than once in the topology.");
    }

    private static PoolPlanVdev Vdev(string section, JsonNode? node)
    {
        var vdev = PoolPlanFields.Record(node, $"A '{section}' vdev", ["type", "disks"], []);
        var type = PoolPlanFields.Text(vdev, "type", "A vdev");
        PoolPlanTopologyRules.RequireType(section, type);
        var members = PoolPlanFields.List(vdev, "disks", "A vdev").Select(Member).ToArray();
        PoolPlanTopologyRules.RequireCount(type, members.Length);
        return new PoolPlanVdev(section, type, members);
    }

    private static PoolPlanMember Member(JsonNode? node)
    {
        var member = PoolPlanFields.Record(node, "A declared disk", ["id", "serial"], ["model", "device", "subsystem"]);
        var device = PoolPlanFields.OptionalText(member, "device", "A declared disk");
        return new PoolPlanMember(
            PoolPlanFields.Text(member, "id", "A declared disk"),
            PoolPlanFields.Text(member, "serial", "A declared disk"),
            PoolPlanFields.OptionalText(member, "model", "A declared disk"),
            device is null ? null : PoolPlanFields.Device(device, "A declared disk"),
            PoolPlanFields.OptionalText(member, "subsystem", "A declared disk"));
    }
}
