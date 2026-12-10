using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that read existing test identities and data through recovered services.</summary>
internal static class RecoveryCommandLine
{
    /// <summary>Creates <c>recovery verify</c>.</summary>
    internal static Command Create(RecoveryOperator? verify = null)
    {
        var command = new Command("recovery", "Read existing test identities and data through recovered services.");
        RecoveryOperator.AddCommand(command, verify);
        return command;
    }
}
