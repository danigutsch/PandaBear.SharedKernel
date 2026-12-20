using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes the Technitium blocking policy operator as commands.</summary>
internal static class AdblockCommandLine
{
    /// <summary>Adds the <c>plan</c>, <c>verify</c> and <c>apply</c> commands.</summary>
    public static void Add(Command parent, AdblockOperator? operation = null)
    {
        var controller = operation ?? new();
        DeclaredStateCommand.Add(parent, "Private versioned blocking declaration.",
        [
            new("plan", "Read the server and list what apply would change without changing it."),
            new("verify", "Fail on drift, an unloaded block list, a blocked allow name or blocking that does not block."),
            new("apply", "Converge the server on an enforce declaration, then read it again and prove resolution."),
        ], async (args, verb, site, ct) => await controller.Run(args.InvocationConfiguration, verb, site, ct).ConfigureAwait(false));
    }
}
