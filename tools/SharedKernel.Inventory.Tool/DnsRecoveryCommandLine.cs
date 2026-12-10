using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes the scoped recovery override of a secondary DNS server as commands.</summary>
internal static class DnsRecoveryCommandLine
{
    /// <summary>Creates the <c>recovery</c> command with its <c>plan</c>, <c>verify</c> and <c>apply</c> verbs.</summary>
    /// <param name="operation">The operator, or <see langword="null"/> for the default one.</param>
    internal static Command Create(DnsRecoveryOperator? operation = null)
    {
        var controller = operation ?? new();
        var recovery = new Command("recovery", "Plan, verify and apply scoped A-record overrides on a secondary DNS server during recovery.");
        foreach (var verb in new[] { "plan", "verify", "apply" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned recovery DNS declaration." };
            var service = new Option<string>("--service") { Required = true, Description = "Service key from the declaration whose name is overridden." };
            var target = new Option<string>("--target") { Required = true, Description = "Where the name points: a key of the declaration's targets. Pointing it at the primary one is the release." };
            var command = new Command(verb, verb switch
            {
                "plan" => "Read the secondary server and print the override without changing it.",
                "verify" => "Exit 1 unless the server already holds exactly the declared override.",
                _ => "Create or converge the override, then read it again and require a match."
            }) { site, service, target };
            var ack = new Option<bool>("--ack") { Description = "Acknowledge the change; isolation and readiness stay the controller's prerequisites." };
            if (verb == "apply")
            {
                command.Options.Add(ack);
            }

            command.SetAction((args, ct) => controller.Run(args.InvocationConfiguration, verb, args.GetRequiredValue(site), args.GetRequiredValue(service),
                args.GetRequiredValue(target), verb == "apply" && args.GetValue(ack), ct));
            recovery.Subcommands.Add(command);
        }

        return recovery;
    }
}
