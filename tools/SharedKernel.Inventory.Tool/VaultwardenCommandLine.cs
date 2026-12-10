using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that check a Vaultwarden deployment from a private declaration.</summary>
internal static class VaultwardenCommandLine
{
    /// <summary>Creates <c>vaultwarden smoke</c>.</summary>
    internal static Command Create(VaultwardenSmokeOperator? smoke = null)
    {
        var command = new Command("vaultwarden", "Check a Vaultwarden deployment from a private versioned declaration.");
        VaultwardenSmokeOperator.AddCommand(command, smoke);
        return command;
    }
}
