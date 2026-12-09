using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Projects the supported TrueNAS allocation classes with their original ordering.</summary>
internal static class PoolTopology
{
    private static readonly string[] Sections = ["data", "cache", "log", "special", "dedup"];

    /// <summary>Matches native vdev classes and members to their reviewed declarations.</summary>
    /// <exception cref="InvalidDataException">A native topology section differs or is unsupported.</exception>
    internal static JsonObject Resolve(string name, JsonElement pool, JsonElement? live, PoolDisks disks)
    {
        var desired = Read(pool);
        var actual = live is { } active ? Read(active) : default;
        var result = new JsonObject();
        foreach (var section in Sections)
        {
            var groups = PoolFields.Items(desired, section, optional: true);
            var observed = PoolFields.Items(actual, section, optional: true);
            if (live.HasValue && groups.Length != observed.Length)
            {
                throw new InvalidDataException($"The observed vdev count differs in the '{section}' topology.");
            }

            var output = new JsonArray();
            for (var index = 0; index < groups.Length; index++)
            {
                output.Add((JsonNode)Group(name, groups[index], live.HasValue ? observed[index] : null, disks));
            }

            result[section] = output;
        }

        return result;
    }

    private static JsonObject Group(string name, JsonElement group, JsonElement? observed, PoolDisks disks)
    {
        var type = PoolFields.Required(group, "type");
        var members = new JsonArray();
        if (observed is { } native)
        {
            if (PoolFields.Required(native, "type") != type)
            {
                throw new InvalidDataException("The observed vdev type differs from the declaration.");
            }

            var children = PoolFields.Items(native, "children");
            var references = PoolFields.Items(group, "disk_identifiers", optional: true);
            if (references.Length > 0 && references.Length != children.Length)
            {
                throw new InvalidDataException("The observed vdev member count differs from the declaration.");
            }

            foreach (var child in children)
            {
                members.Add((JsonNode)disks.FromChild(child, name));
            }
        }
        else
        {
            foreach (var reference in PoolFields.Items(group, "disk_identifiers"))
            {
                members.Add((JsonNode)disks.FromFacts(reference, name));
            }
        }

        if (members.Count == 0)
        {
            throw new InvalidDataException("A vdev must have disk members.");
        }

        return new JsonObject { ["type"] = type, ["disk_identifiers"] = members };
    }

    private static JsonElement Read(JsonElement pool)
    {
        var topology = PoolFields.Get(pool, "topology");
        if (topology.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("The pool requires a topology object.");
        }

        foreach (var section in topology.EnumerateObject())
        {
            if (!Sections.Contains(section.Name, StringComparer.Ordinal)
                && !(section.Value.ValueKind == JsonValueKind.Array && section.Value.GetArrayLength() == 0))
            {
                throw new InvalidDataException("The pool contains an unsupported populated topology section.");
            }
        }

        return topology;
    }
}
