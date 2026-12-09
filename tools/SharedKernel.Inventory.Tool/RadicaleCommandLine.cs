using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds <c>radicale verify-restore</c>.</summary>
internal static class RadicaleCommandLine
{
    /// <summary>Creates the <c>radicale</c> command.</summary>
    internal static Command Create()
    {
        var root = new Option<string>("--root") { Required = true, Description = "The restored collection root directory." };
        var canary = new Option<string>("--canary-uid") { Required = true, Description = "UID of the canary event that the configuration lane plants; obtain it independently of the restored tree." };
        var expect = new Option<string[]>("--expect") { Description = "A collection that must be present, for example shared/family. Repeat for each collection." };
        var verify = new Command("verify-restore", "Read-only: prove that a restored collections tree is a usable calendar: not empty, every expected collection kept its properties, every item a whole object with a UID, and the canary present. Never follows a link.") { root, canary, expect };
        verify.SetAction((parsed, ct) => RadicaleRestoreOperator.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(root), parsed.GetRequiredValue(canary), parsed.GetValue(expect)!, ct));
        return new Command("radicale", "Observe a restored Radicale installation.") { verify };
    }
}
