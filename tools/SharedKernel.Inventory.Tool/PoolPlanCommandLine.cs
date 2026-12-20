using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only <c>storage pools</c> commands.</summary>
internal static class PoolPlanCommandLine
{
    /// <summary>Creates <c>pools plan</c>.</summary>
    public static Command Create()
    {
        var input = new Option<string>("--input") { Required = true, Description = "Version 1 pool plan JSON file, or '-' for standard input." };
        var plan = new Command("plan", "Decide whether a declared pool needs nothing, an import or a creation, and refuse anything ambiguous. Prints JSON and changes nothing.") { input };
        plan.SetAction(async (parsed, ct) => await PoolPlanOperator.Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(input), ct).ConfigureAwait(false));
        return new Command("pools", "Plan the one safe action for a declared storage pool.") { plan };
    }
}
