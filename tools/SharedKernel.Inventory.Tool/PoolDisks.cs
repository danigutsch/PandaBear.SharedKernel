using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Resolves native topology names and declared disk identities against a single observation.</summary>
internal sealed class PoolDisks
{
    private readonly JsonElement[] _disks;
    private readonly Dictionary<string, JsonElement> _devices = new(StringComparer.Ordinal);
    private readonly PoolDiskOwnership _ownership;
    private readonly HashSet<string> _assigned = new(StringComparer.Ordinal);

    /// <summary>Indexes the complete observation before any pool is resolved.</summary>
    /// <exception cref="InvalidDataException">The appliance returned more than one disk with the same device name.</exception>
    internal PoolDisks(JsonElement[] disks, PoolDiskOwnership ownership)
    {
        _disks = disks;
        _ownership = ownership;
        foreach (var disk in disks)
        {
            Index(PoolFields.Text(disk, "name"), disk);
            Index(PoolFields.Text(disk, "devname"), disk);
        }
    }

    /// <summary>Maps a native vdev child to its observed physical disk.</summary>
    /// <exception cref="InvalidDataException">The referenced device was absent from discovery.</exception>
    internal JsonObject FromChild(JsonElement child, string pool)
    {
        var name = PoolFields.Text(child, "disk") ?? PoolFields.Text(child, "device") ?? PoolFields.Required(child, "name");
        return _devices.TryGetValue(PoolDiskOwnership.Device(name), out var disk) ? Describe(disk, pool)
            : throw new InvalidDataException("The native vdev refers to a device absent from disk discovery.");
    }

    /// <summary>Resolves the declared identifier or its expected device facts.</summary>
    /// <exception cref="InvalidDataException">No known identifier or unique set of device facts exists.</exception>
    internal JsonObject FromFacts(JsonElement reference, string pool)
    {
        var identifier = PoolFields.Text(reference, "identifier");
        if (identifier is not null)
        {
            var exact = _disks.Where(disk => PoolFields.Text(disk, "identifier") == identifier).Take(2).ToArray();
            if (exact.Length > 0)
            {
                return Describe(Unique(exact, "identifier"), pool);
            }
        }

        var facts = new (string Field, string? Expected)[]
        {
            ("serial", PoolFields.Text(reference, "expected_serial")), ("model", PoolFields.Text(reference, "expected_model")),
            ("devname", PoolFields.Text(reference, "expected_devname")), ("subsystem", PoolFields.Text(reference, "expected_subsystem"))
        };
        var specified = facts.Where(fact => fact.Expected is not null).ToArray();
        if (specified.Length == 0)
        {
            throw new InvalidDataException("A disk reference requires a known identifier or matching disk facts.");
        }

        return Describe(Unique(_disks.Where(disk => specified.All(fact => PoolFields.Text(disk, fact.Field) == fact.Expected)), "disk facts"), pool);
    }

    private void Index(string? alias, JsonElement disk)
    {
        if (alias is null)
        {
            return;
        }

        var device = PoolDiskOwnership.Device(alias);
        if (!_devices.TryAdd(device, disk) && !_devices[device].Equals(disk))
        {
            throw new InvalidDataException("Multiple observed disks have the same device name.");
        }
    }

    private static JsonElement Unique(IEnumerable<JsonElement> candidates, string source)
    {
        var matches = candidates.Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidDataException($"Cannot select a unique live disk from the {source}.");
    }

    private static string? DeviceName(JsonElement disk) => PoolFields.Text(disk, "devname") ?? PoolFields.Text(disk, "name");

    private JsonObject Describe(JsonElement disk, string pool)
    {
        _ownership.Check(disk, pool);
        var identifier = PoolFields.Required(disk, "identifier");
        if (!_assigned.Add(identifier))
        {
            throw new InvalidDataException("One disk is assigned to multiple vdev members.");
        }

        return new JsonObject
        {
            ["identifier"] = identifier,
            ["expected_serial"] = PoolFields.Text(disk, "serial") ?? string.Empty,
            ["expected_model"] = PoolFields.Text(disk, "model"),
            ["expected_devname"] = DeviceName(disk) ?? string.Empty,
            ["expected_subsystem"] = PoolFields.Text(disk, "subsystem") ?? string.Empty
        };
    }
}
