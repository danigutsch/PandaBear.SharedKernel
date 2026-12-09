using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes the Technitium blocking policy operator as commands.</summary>
internal static class AdblockCommandLine
{
    /// <summary>Adds the <c>plan</c>, <c>verify</c> and <c>apply</c> commands.</summary>
    internal static void Add(Command parent, AdblockOperator? operation = null)
    {
        var controller = operation ?? new();
        foreach (var verb in new[] { "plan", "verify", "apply" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned blocking declaration." };
            var command = new Command(verb, verb switch
            {
                "plan" => "Read the server and list what apply would change without changing it.",
                "verify" => "Fail on drift, an unloaded block list, a blocked allow name or blocking that does not block.",
                _ => "Converge the server on an enforce declaration, then read it again and prove resolution."
            }) { site };
            command.SetAction((args, ct) => controller.Run(args.InvocationConfiguration, verb, args.GetRequiredValue(site), ct));
            parent.Subcommands.Add(command);
        }
    }
}
