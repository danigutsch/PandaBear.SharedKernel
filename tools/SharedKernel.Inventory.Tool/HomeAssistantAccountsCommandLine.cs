using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Registers the personal-account commands and routes them to the shared appliance runner.</summary>
internal static class HomeAssistantAccountsCommandLine
{
    /// <summary>Builds the <c>accounts</c> group with its read-only and applying verbs.</summary>
    public static Command Create(HomeAssistantAppliance appliance)
    {
        var group = new Command("accounts", "Reconcile the declared people's personal administrator accounts and report undeclared ones.");
        var reset = new Option<bool>("--reset-password") { Description = "Force each declared password back onto existing accounts. Without it a password is set only when an account is created." };
        DeclaredStateCommand.Add(group, "Private versioned site declaration with the owner, credential references and people.",
        [
            new("plan", "Read the accounts and report drift without changing anything."),
            new("apply", "Create missing accounts and verify them with an independent login."),
            new("verify", "Read the accounts and report drift without changing anything."),
        ], async (args, verb, site, ct) => await appliance.Run(args.InvocationConfiguration, site, static declared => declared.People is not null,
            "Home Assistant did not confirm the declared accounts.", async (context, token) => await new HomeAssistantAccountsReconciliation(context).Execute(verb, args.GetValue(reset), token).ConfigureAwait(false), ct).ConfigureAwait(false),
            (_, command) => command.Options.Add(reset));

        return group;
    }
}
