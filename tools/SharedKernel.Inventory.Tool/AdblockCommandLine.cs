using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes the Technitium blocking policy operator as commands.</summary>
internal static class AdblockCommandLine
{
    /// <summary>Adds the <c>plan</c>, <c>verify</c> and <c>apply</c> commands.</summary>
    internal static void Add(Command parent, AdblockOperator? operation = null)
    {
        var controller = operation ?? new();
        DeclaredStateCommand.Add(parent, "Private versioned blocking declaration.",
        [
            new("plan", "Read the server and list what apply would change without changing it."),
            new("verify", "Fail on drift, an unloaded block list, a blocked allow name or blocking that does not block."),
            new("apply", "Converge the server on an enforce declaration, then read it again and prove resolution."),
        ], (args, verb, site, ct) => controller.Run(args.InvocationConfiguration, verb, site, ct));
    }
}
