namespace SharedKernel.Inventory.Tool;

/// <summary>Refuses a plan when a declared disk or the declared identity already belongs to something else.</summary>
internal static class PoolPlanOwnership
{
    /// <summary>Checks the disks and the identity against every other imported or importable pool.</summary>
    /// <exception cref="FormatException">A disk is claimed by another pool, or the declared GUID is held by a pool with another name.</exception>
    internal static void Check(PoolPlanInput input, IReadOnlyList<PoolPlanPlacement> placements)
    {
        foreach (var disk in placements.SelectMany(placement => placement.Disks))
        {
            if (disk.Pool is not null && disk.Pool != input.Name)
            {
                throw new FormatException($"The declared disk '{disk.Id}' belongs to the pool '{disk.Pool}'.");
            }

            if (input.Live.Any(pool => pool.Name != input.Name && Members(pool).Contains(disk.Device, StringComparer.Ordinal))
                || input.Importable.Any(pool => pool.Name != input.Name && pool.Devices.Contains(disk.Device, StringComparer.Ordinal)))
            {
                throw new FormatException($"The declared disk '{disk.Id}' is a member of another pool.");
            }
        }

        if (input.Guid is not null && (input.Live.Any(pool => pool.Name != input.Name && pool.Guid == input.Guid)
            || input.Importable.Any(pool => pool.Name != input.Name && pool.Guid == input.Guid)))
        {
            throw new FormatException("The declared GUID belongs to a pool with another name.");
        }
    }

    /// <summary>Requires that no declared disk carries a pool label, which a create would destroy.</summary>
    /// <exception cref="FormatException">A declared disk carries a label.</exception>
    internal static void RequireBlank(IReadOnlyList<PoolPlanPlacement> placements)
    {
        foreach (var disk in placements.SelectMany(placement => placement.Disks).Where(disk => disk.Pool is not null))
        {
            throw new FormatException($"The declared disk '{disk.Id}' carries a pool label, so the pool cannot be created on it.");
        }
    }

    /// <summary>Lists the device names of every vdev of an imported pool.</summary>
    internal static IEnumerable<string> Members(PoolPlanLivePool pool) => pool.Vdevs.SelectMany(vdev => vdev.Devices);
}
