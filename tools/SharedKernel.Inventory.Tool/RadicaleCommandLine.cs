using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds <c>radicale verify-restore</c>.</summary>
internal static class RadicaleCommandLine
{
    /// <summary>Creates the <c>radicale</c> command.</summary>
    /// <param name="smoke">The smoke operator to use, or <see langword="null"/> for the real transport and environment.</param>
    public static Command Create(RadicaleSmokeOperator? smoke = null)
    {
        var root = new Option<string>("--root") { Required = true, Description = "The restored collection root directory." };
        var canary = new Option<string>("--canary-uid") { Required = true, Description = "UID of the canary event that the configuration lane plants; obtain it independently of the restored tree." };
        var expect = new Option<string[]>("--expect") { Description = "A collection that must be present, for example shared/family. Repeat for each collection." };
        var links = new Option<string[]>("--link-name") { Description = "The file name of a symbolic link that the configuration lane keeps in the tree, for example family. Such a link is accepted when it is relative and stays inside the root, and is never followed. Repeat for each name." };
        var verify = new Command("verify-restore", "Read-only: prove that a restored collections tree is a usable calendar: not empty, every expected collection kept its properties, every item a whole object with a UID, and the canary present. Never follows a link.") { root, canary, expect, links };
        verify.SetAction(async (parsed, ct) => await RadicaleRestoreOperator.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(root), parsed.GetRequiredValue(canary), parsed.GetValue(expect)!, parsed.GetValue(links)!, ct).ConfigureAwait(false));
        var command = new Command("radicale", "Observe a Radicale installation, restored or live.") { verify };
        RadicaleSmokeOperator.AddCommand(command, smoke);
        return command;
    }
}
