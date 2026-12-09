using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that audit and re-apply Authentik from a private declaration.</summary>
internal static class AuthentikCommandLine
{
    /// <summary>Creates <c>authentik audit</c> and <c>authentik blueprints</c>.</summary>
    internal static Command Create(AuthentikAuditOperator? audit = null, AuthentikBlueprintOperator? blueprints = null)
    {
        var objects = new Command("audit", "Report and export the live Authentik objects that no declaration accounts for.");
        AuthentikAuditOperator.AddCommands(objects, audit);
        var instances = new Command("blueprints", "Plan, apply and verify the declared Authentik blueprint instances.");
        AuthentikBlueprintOperator.AddCommands(instances, blueprints);
        return new Command("authentik", "Govern an Authentik instance from a private versioned declaration.") { objects, instances };
    }
}
