using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes the Technitium DHCP scope operator as commands.</summary>
internal static class DhcpCommandLine
{
    /// <summary>Adds the <c>summary</c>, <c>plan</c>, <c>verify</c> and <c>apply</c> commands.</summary>
    internal static void Add(Command parent, DhcpOperator? operation = null)
    {
        var controller = operation ?? new();
        foreach (var verb in new[] { "summary", "plan", "verify", "apply" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned DHCP declaration." };
            var command = new Command(verb, verb switch
            {
                "summary" => "Print the validated declaration without contacting any server.",
                "plan" => "Read the server and list what apply would change without changing it.",
                "verify" => "Fail on drift, or on a scope that exists before the declared cutover.",
                _ => "Create or converge the scope and its reservations when the declaration sets cutover: true, then read it again."
            }) { site };
            command.SetAction((args, ct) => controller.Run(args.InvocationConfiguration, verb, args.GetRequiredValue(site), ct));
            parent.Subcommands.Add(command);
        }
    }
}
