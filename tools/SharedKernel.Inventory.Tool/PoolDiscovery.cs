using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reconciles declared pools with a complete read-only middleware observation.</summary>
internal static class PoolDiscovery
{
    /// <summary>Creates all overrides from a versioned snapshot before returning any result.</summary>
    /// <exception cref="InvalidDataException">The observation or declaration is invalid or ambiguous.</exception>
    internal static JsonObject Resolve(JsonElement snapshot)
    {
        var version = PoolFields.Get(snapshot, "version");
        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema) || schema != 1)
        {
            throw new InvalidDataException("Supply a version 1 pool discovery snapshot.");
        }

        var desired = PoolFields.Items(snapshot, "desired");
        if (desired.Length == 0)
        {
            throw new InvalidDataException("Declare at least one pool.");
        }

        var active = PoolFields.Items(snapshot, "active").ToLookup(pool => PoolFields.Required(pool, "name"), StringComparer.Ordinal);
        if (active.Any(group => group.Count() > 1))
        {
            throw new InvalidDataException("Multiple active pools share a name.");
        }

        var ownership = new PoolDiskOwnership(PoolFields.Items(snapshot, "bootDisks"), active.SelectMany(group => group));
        var disks = new PoolDisks(PoolFields.Items(snapshot, "disks"), ownership);
        var importable = PoolFields.Items(snapshot, "importable").ToLookup(pool => PoolFields.Required(pool, "name"), StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var resolutions = new JsonArray();
        foreach (var pool in desired)
        {
            var name = PoolFields.Required(pool, "name");
            if (!names.Add(name))
            {
                throw new InvalidDataException("The desired pool name occurs more than once.");
            }

            var live = Single(active[name]);
            var resolution = new JsonObject { ["name"] = name, ["state"] = PoolFields.Text(pool, "state") ?? "present" };
            if (live is { } observed)
            {
                var guid = RequireGuid(observed);
                var expected = PoolFields.GuidValue(pool, "match_guid") ?? PoolFields.GuidValue(pool, "import_guid");
                if (expected is not null && guid != expected)
                {
                    throw new InvalidDataException("The active pool GUID differs from the declared identity.");
                }

                resolution["match_guid"] = guid;
            }

            resolution["topology"] = PoolTopology.Resolve(name, pool, live, disks);
            if (!live.HasValue && ImportGuid(pool, importable[name]) is { } candidate)
            {
                resolution["import_guid"] = candidate;
            }

            resolutions.Add((JsonNode)resolution);
        }

        return new JsonObject { ["pools"] = resolutions };
    }

    private static JsonElement? Single(IEnumerable<JsonElement> candidates)
    {
        var matches = candidates.Take(2).ToArray();
        return matches.Length switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new InvalidDataException("Multiple native pools match the selection.")
        };
    }

    private static string RequireGuid(JsonElement pool)
        => PoolFields.GuidValue(pool, "guid") ?? throw new InvalidDataException("The observed pool has no GUID.");

    private static string? ImportGuid(JsonElement desired, IEnumerable<JsonElement> candidates)
    {
        var expected = PoolFields.GuidValue(desired, "import_guid");
        var selected = Single(candidates.Where(item => expected is null || RequireGuid(item) == expected));
        if (selected is { } candidate)
        {
            return RequireGuid(candidate);
        }

        return expected is null ? null : throw new InvalidDataException("The declared import GUID was absent from discovery.");
    }
}
