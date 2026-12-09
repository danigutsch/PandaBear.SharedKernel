using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that converge Forgejo governance from a private declaration.</summary>
internal static class ForgejoCommandLine
{
    /// <summary>Creates <c>forgejo protection</c> (with its <c>audit</c>), <c>forgejo access</c> <c>forgejo smoke</c> and <c>forgejo runners</c>.</summary>
    internal static Command Create(ForgejoProtectionOperator? protection = null, ForgejoAccessOperator? access = null, ForgejoAuditOperator? audit = null, ForgejoSmokeOperator? smoke = null, ForgejoRunnersOperator? runners = null)
    {
        var protect = new Command("protection", "Plan, apply and verify branch protection of the declared repositories.");
        ForgejoProtectionOperator.AddCommands(protect, protection);
        ForgejoAuditOperator.AddCommand(protect, audit);
        var team = new Command("access", "Plan, apply and verify the declared members of an organization team.");
        ForgejoAccessOperator.AddCommands(team, access);
        var command = new Command("forgejo", "Govern a Forgejo instance from a private versioned declaration.") { protect, team };
        ForgejoSmokeOperator.AddCommand(command, smoke);
        ForgejoRunnersOperator.AddCommands(command, runners);
        return command;
    }
}
