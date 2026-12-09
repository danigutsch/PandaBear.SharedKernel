using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks selected physical disks against boot media, pool membership and all observed allocation classes.</summary>
internal sealed class PoolDiskOwnership
{
    private readonly HashSet<string> _boot = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _active = new(StringComparer.Ordinal);

    /// <summary>Indexes the boot pool and every imported pool before resolving a declaration.</summary>
    /// <exception cref="InvalidDataException">Boot or pool topology observations are missing, malformed or conflicting.</exception>
    internal PoolDiskOwnership(JsonElement[] boot, IEnumerable<JsonElement> pools)
    {
        foreach (var item in boot)
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
            {
                throw new InvalidDataException("Boot disk discovery must return device names.");
            }

            _boot.Add(Device(item.GetString()!));
        }

        if (_boot.Count == 0)
        {
            throw new InvalidDataException("Boot disk discovery returned no devices.");
        }

        foreach (var pool in pools)
        {
            var name = PoolFields.Required(pool, "name");
            var topology = PoolFields.Get(pool, "topology");
            if (topology.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("The observed pool requires a topology object.");
            }

            foreach (var section in topology.EnumerateObject())
            {
                foreach (var node in PoolFields.Items(topology, section.Name))
                {
                    Record(node, name);
                }
            }
        }
    }

    /// <summary>Accepts the two native spellings for a whole disk device.</summary>
    /// <exception cref="InvalidDataException">The observed name does not identify a whole disk device.</exception>
    internal static string Device(string name)
    {
        var device = name.StartsWith("/dev/", StringComparison.Ordinal) ? name[5..] : name;
        return string.IsNullOrWhiteSpace(device) || device.Contains('/', StringComparison.Ordinal) || device is "." or ".."
            ? throw new InvalidDataException("A disk observation contains an invalid device name.") : device;
    }

    /// <summary>Requires an explicit pool observation and refuses any contradictory owner.</summary>
    /// <exception cref="InvalidDataException">The disk has no usable name or its ownership conflicts with the declaration.</exception>
    internal void Check(JsonElement disk, string pool)
    {
        var owner = PoolFields.Get(disk, "pool");
        if (owner.ValueKind != JsonValueKind.Null && !(owner.ValueKind == JsonValueKind.String && owner.GetString() == pool))
        {
            throw new InvalidDataException("Disk discovery did not confirm availability for the selected pool.");
        }

        var name = PoolFields.Text(disk, "devname");
        var alias = PoolFields.Text(disk, "name");
        CheckDevice(name ?? alias ?? throw new InvalidDataException("The selected disk has no observed device name."), pool);
        if (alias is not null && alias != name)
        {
            CheckDevice(alias, pool);
        }
    }

    private void CheckDevice(string alias, string pool)
    {
        var device = Device(alias);
        if (_boot.Contains(device) || (_active.TryGetValue(device, out var name) && name != pool))
        {
            throw new InvalidDataException("The selected disk belongs to the boot pool or another active pool.");
        }
    }

    private void Record(JsonElement node, string pool)
    {
        var children = PoolFields.Items(node, "children", optional: true);
        if (children.Length > 0)
        {
            foreach (var child in children)
            {
                Record(child, pool);
            }

            return;
        }

        var alias = PoolFields.Text(node, "disk") ?? PoolFields.Text(node, "device") ?? PoolFields.Required(node, "name");
        var device = Device(alias);
        if (!_active.TryAdd(device, pool) && _active[device] != pool)
        {
            throw new InvalidDataException("One disk appears in multiple active pools.");
        }
    }
}
