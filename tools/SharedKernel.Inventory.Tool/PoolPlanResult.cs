using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the deterministic plan document.</summary>
internal static class PoolPlanResult
{
    /// <summary>Builds a plan with the action, its reason, the pool identifier when one is known and the resolved topology.</summary>
    internal static JsonObject Create(string name, string action, string reason, string? guid, IReadOnlyList<PoolPlanPlacement> placements)
    {
        var topology = new JsonObject();
        foreach (var section in PoolPlanTopologyRules.Sections)
        {
            var vdevs = new JsonArray();
            foreach (var placement in placements.Where(placement => placement.Section == section))
            {
                var disks = new JsonArray();
                foreach (var disk in placement.Disks)
                {
                    disks.Add((JsonNode)new JsonObject { ["id"] = disk.Id, ["device"] = disk.Device, ["serial"] = disk.Serial });
                }

                vdevs.Add((JsonNode)new JsonObject { ["type"] = placement.Type, ["disks"] = disks });
            }

            topology[section] = vdevs;
        }

        var plan = new JsonObject { ["version"] = 1, ["pool"] = name, ["action"] = action, ["reason"] = reason };
        if (guid is not null)
        {
            plan["guid"] = guid;
        }

        plan["topology"] = topology;
        return plan;
    }
}
