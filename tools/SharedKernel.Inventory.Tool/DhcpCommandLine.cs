using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes the Technitium DHCP scope operator as commands.</summary>
internal static class DhcpCommandLine
{
    /// <summary>Adds the <c>summary</c>, <c>plan</c>, <c>verify</c> and <c>apply</c> commands.</summary>
    public static void Add(Command parent, DhcpOperator? operation = null)
    {
        var controller = operation ?? new();
        DeclaredStateCommand.Add(parent, "Private versioned DHCP declaration.",
        [
            new("summary", "Print the validated declaration without contacting any server."),
            new("plan", "Read the server and list what apply would change without changing it."),
            new("verify", "Fail on drift, or on a scope that exists before the declared cutover."),
            new("apply", "Create or converge the scope and its reservations when the declaration sets cutover: true, then read it again."),
        ], async (args, verb, site, ct) => await controller.Run(args.InvocationConfiguration, verb, site, ct).ConfigureAwait(false));
    }
}
