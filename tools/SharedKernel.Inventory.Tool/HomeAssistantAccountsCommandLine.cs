using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Registers the personal-account commands and routes them to the shared appliance runner.</summary>
internal static class HomeAssistantAccountsCommandLine
{
    /// <summary>Builds the <c>accounts</c> group with its read-only and applying verbs.</summary>
    internal static Command Create(HomeAssistantAppliance appliance)
    {
        var group = new Command("accounts", "Reconcile the declared people's personal administrator accounts and report undeclared ones.");
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned site declaration with the owner, credential references and people." };
            var reset = new Option<bool>("--reset-password") { Description = "Force each declared password back onto existing accounts. Without it a password is set only when an account is created." };
            var command = new Command(verb, verb == "apply" ? "Create missing accounts and verify them with an independent login." : "Read the accounts and report drift without changing anything.") { site, reset };
            command.SetAction((args, ct) => appliance.Run(args.InvocationConfiguration, args.GetRequiredValue(site), static declared => declared.People is not null,
                "Home Assistant did not confirm the declared accounts.", (context, token) => new HomeAssistantAccountsReconciliation(context).Execute(verb, args.GetValue(reset), token), ct));
            group.Subcommands.Add(command);
        }

        return group;
    }
}
