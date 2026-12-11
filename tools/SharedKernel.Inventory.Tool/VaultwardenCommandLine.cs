using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that check a Vaultwarden deployment and keep its shared collection in step with a private declaration.</summary>
internal static class VaultwardenCommandLine
{
    /// <summary>Creates <c>vaultwarden</c> with its <c>smoke</c> and <c>sync</c> commands.</summary>
    /// <param name="smoke">Runs <c>vaultwarden smoke</c>; the real operator when <see langword="null"/>.</param>
    /// <param name="sync">Runs <c>vaultwarden sync</c>; the real operator when <see langword="null"/>.</param>
    internal static Command Create(VaultwardenSmokeOperator? smoke = null, VaultwardenOperator? sync = null)
    {
        var command = new Command("vaultwarden", "Check a Vaultwarden deployment and keep its shared collection in step with a private versioned declaration.");
        VaultwardenSmokeOperator.AddCommand(command, smoke);
        command.Add(VaultwardenSyncCommandLine.Create(sync));
        return command;
    }
}
