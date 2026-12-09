using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the <c>authentik people</c> commands that manage the Authentik accounts of the declared people.</summary>
internal static class AuthentikPeopleCommandLine
{
    /// <summary>Creates <c>people plan|apply|verify|links|mfa-reset|offboard|posture</c>.</summary>
    internal static Command Create(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
    {
        var session = new AuthentikSession(openTransport, readSecret);
        var people = new Command("people", "Manage the Authentik accounts of the declared people: reconcile, hand over, reset a second factor, offboard and report posture.");
        AuthentikPeopleOperator.AddCommands(people, session);
        AuthentikLinksOperator.AddCommand(people, session);
        AuthentikMfaResetOperator.AddCommand(people, session);
        AuthentikOffboardOperator.AddCommand(people, session);
        AuthentikPostureOperator.AddCommand(people, session);
        return people;
    }

    /// <summary>Creates the <c>--site</c> option that every people command needs.</summary>
    internal static Option<string> SiteOption()
        => new("--site") { Required = true, Description = "Private versioned Authentik declaration with a people section and an API token reference." };
}
