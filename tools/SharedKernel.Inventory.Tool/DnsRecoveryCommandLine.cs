using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes the scoped recovery override of a secondary DNS server as commands.</summary>
internal static class DnsRecoveryCommandLine
{
    /// <summary>Creates the <c>recovery</c> command with its <c>plan</c>, <c>verify</c> and <c>apply</c> verbs.</summary>
    /// <param name="operation">The operator, or <see langword="null"/> for the default one.</param>
    public static Command Create(DnsRecoveryOperator? operation = null)
    {
        var controller = operation ?? new();
        var recovery = new Command("recovery", "Plan, verify and apply scoped A-record overrides on a secondary DNS server during recovery.");
        var service = new Option<string>("--service") { Required = true, Description = "Service key from the declaration whose name is overridden." };
        var target = new Option<string>("--target") { Required = true, Description = "Where the name points: a key of the declaration's targets. Pointing it at the primary one is the release." };
        var ack = new Option<bool>("--ack") { Description = "Acknowledge the change; isolation and readiness stay the controller's prerequisites." };
        DeclaredStateCommand.Add(recovery, "Private versioned recovery DNS declaration.",
        [
            new("plan", "Read the secondary server and print the override without changing it."),
            new("verify", "Exit 1 unless the server already holds exactly the declared override."),
            new("apply", "Create or converge the override, then read it again and require a match."),
        ], async (args, verb, site, ct) => await controller.Run(args.InvocationConfiguration, verb, site, args.GetRequiredValue(service), args.GetRequiredValue(target), verb == "apply" && args.GetValue(ack), ct).ConfigureAwait(false),
            (verb, command) =>
            {
                command.Options.Add(service);
                command.Options.Add(target);
                if (verb == "apply")
                {
                    command.Options.Add(ack);
                }
            });

        return recovery;
    }
}
