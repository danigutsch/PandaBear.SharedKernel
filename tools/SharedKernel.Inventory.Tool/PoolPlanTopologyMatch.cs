namespace SharedKernel.Inventory.Tool;

/// <summary>Compares the declared topology with the vdevs of an imported pool, ignoring member and vdev order.</summary>
internal static class PoolPlanTopologyMatch
{
    /// <summary>Returns whether both sides have the same vdev types and members in every allocation class.</summary>
    internal static bool Equal(IReadOnlyList<PoolPlanPlacement> declared, PoolPlanLivePool live)
    {
        var wanted = declared.Select(placement => Key(placement.Section, placement.Type, placement.Disks.Select(disk => disk.Device)));
        var found = live.Vdevs.Select(vdev => Key(vdev.Section, vdev.Type, vdev.Devices));
        return wanted.Order(StringComparer.Ordinal).SequenceEqual(found.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    private static string Key(string section, string type, IEnumerable<string> devices)
        => $"{section}\n{type}\n{string.Join('\n', devices.Order(StringComparer.Ordinal))}";
}
