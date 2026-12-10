using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Decides the one safe action for a declared pool: nothing, import, create or refuse.</summary>
internal static class PoolPlanner
{
    /// <summary>Plans the pool from a validated document.</summary>
    /// <exception cref="FormatException">The observations do not allow a safe action.</exception>
    internal static JsonObject Plan(PoolPlanInput input)
    {
        var placements = PoolPlanDisks.Resolve(input);
        PoolPlanOwnership.Check(input, placements);
        if (input.Live.FirstOrDefault(pool => pool.Name == input.Name) is { } live)
        {
            return Existing(input, placements, live);
        }

        return input.Importable.Any(pool => pool.Name == input.Name) ? Import(input, placements) : Create(input, placements);
    }

    private static JsonObject Existing(PoolPlanInput input, IReadOnlyList<PoolPlanPlacement> placements, PoolPlanLivePool live)
    {
        if (input.Importable.Any(pool => pool.Name == input.Name))
        {
            throw new FormatException($"The pool '{input.Name}' is both imported and importable.");
        }

        if (input.Guid is not null && input.Guid != live.Guid)
        {
            throw new FormatException($"The pool '{input.Name}' exists with another GUID than the declared one.");
        }

        return PoolPlanTopologyMatch.Equal(placements, live)
            ? PoolPlanResult.Create(input.Name, "none", "the imported pool already matches the declared topology", live.Guid, placements)
            : throw new FormatException($"The pool '{input.Name}' exists but its topology differs from the declared one.");
    }

    private static JsonObject Import(PoolPlanInput input, IReadOnlyList<PoolPlanPlacement> placements)
    {
        if (input.Guid is null)
        {
            throw new FormatException($"The pool '{input.Name}' is importable but declares no GUID to import.");
        }

        var candidate = input.Importable.FirstOrDefault(pool => pool.Name == input.Name && pool.Guid == input.Guid)
            ?? throw new FormatException($"No importable pool named '{input.Name}' has the declared GUID.");
        var wanted = placements.SelectMany(placement => placement.Disks).Select(disk => disk.Device);
        return wanted.Order(StringComparer.Ordinal).SequenceEqual(candidate.Devices.Order(StringComparer.Ordinal), StringComparer.Ordinal)
            ? PoolPlanResult.Create(input.Name, "import", "an exported pool with the declared name, GUID and disks exists", candidate.Guid, placements)
            : throw new FormatException($"The importable pool '{input.Name}' sits on other disks than the declared ones.");
    }

    private static JsonObject Create(PoolPlanInput input, IReadOnlyList<PoolPlanPlacement> placements)
    {
        if (input.Guid is not null && !input.Recreate)
        {
            throw new FormatException($"The pool '{input.Name}' declares a GUID but is neither imported nor importable; declare 'recreate' to build it again.");
        }

        PoolPlanOwnership.RequireBlank(placements);
        var reason = input.Recreate ? "the declared pool is gone and its recreation is declared" : "no pool of this name exists and every declared disk is blank";
        return PoolPlanResult.Create(input.Name, "create", reason, null, placements);
    }
}
