namespace SharedKernel.Inventory.Tool;

/// <summary>The allocation classes and vdev types a pool plan accepts, and how many disks each vdev needs.</summary>
internal static class PoolPlanTopologyRules
{
    /// <summary>The allocation classes in the order a plan reports them.</summary>
    internal static readonly string[] Sections = ["data", "cache", "log", "special", "dedup"];

    /// <summary>Requires that the vdev type exists in the allocation class.</summary>
    /// <exception cref="FormatException">The type is not supported in the class.</exception>
    internal static void RequireType(string section, string type)
    {
        var allowed = section switch
        {
            "data" => new[] { "stripe", "mirror", "raidz1", "raidz2", "raidz3" },
            "cache" => ["stripe"],
            _ => ["stripe", "mirror"]
        };
        if (!allowed.Contains(type, StringComparer.Ordinal))
        {
            throw new FormatException($"The vdev type '{type}' is not supported in the '{section}' class.");
        }
    }

    /// <summary>Requires a disk count that the vdev type can be created with.</summary>
    /// <exception cref="FormatException">The count is too small, or not exactly one for a stripe.</exception>
    internal static void RequireCount(string type, int count)
    {
        var minimum = type switch
        {
            "stripe" => 1,
            "mirror" or "raidz1" => 2,
            "raidz2" => 3,
            _ => 4
        };
        if (count < minimum || (type == "stripe" && count != 1))
        {
            throw new FormatException($"A '{type}' vdev cannot have {count} disks.");
        }
    }
}
