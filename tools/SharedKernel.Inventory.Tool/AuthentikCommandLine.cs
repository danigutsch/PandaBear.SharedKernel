using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that audit and re-apply Authentik from a private declaration.</summary>
internal static class AuthentikCommandLine
{
    /// <summary>Creates <c>authentik audit</c>, <c>authentik blueprints</c>, <c>authentik people</c> and <c>authentik smoke</c>.</summary>
    internal static Command Create(AuthentikAuditOperator? audit = null, AuthentikBlueprintOperator? blueprints = null, AuthentikSmokeOperator? smoke = null,
        Func<HttpMessageHandler>? openPeopleTransport = null, Func<string, string?>? readPeopleSecret = null)
    {
        var objects = new Command("audit", "Report and export the live Authentik objects that no declaration accounts for.");
        AuthentikAuditOperator.AddCommands(objects, audit);
        var instances = new Command("blueprints", "Plan, apply and verify the declared Authentik blueprint instances.");
        AuthentikBlueprintOperator.AddCommands(instances, blueprints);
        var command = new Command("authentik", "Govern an Authentik instance from a private versioned declaration.") { objects, instances, AuthentikPeopleCommandLine.Create(openPeopleTransport, readPeopleSecret) };
        AuthentikSmokeOperator.AddCommand(command, smoke);
        return command;
    }
}
