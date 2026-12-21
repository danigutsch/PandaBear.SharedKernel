using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds <c>ntfy restore verify</c>.</summary>
internal static class NtfyRestoreCommandLine
{
    /// <summary>Creates the <c>restore</c> command.</summary>
    public static Command Create()
    {
        var site = new SiteOption("The versioned ntfy declaration; its devices that read the topic on the server are the ones that must have survived.");
        var database = new Option<string>("--database") { Required = true, Description = "The restored ntfy auth.db." };
        var topic = new Option<string>("--topic") { Required = true, Description = "The topic that every declared device must be able to read." };
        var server = new Option<string>("--server") { DefaultValueFactory = _ => "primary", Description = "The declared server whose devices are expected." };
        var verify = new Command("verify", "Read-only: prove that a restored ntfy auth database still holds each declared device user, with its password hash, not tombstoned and with a read grant on the topic. Never writes beside the file.") { site, database, topic, server };
        verify.SetAction(async (parsed, ct) => await NtfyRestoreOperator.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetRequiredValue(database), parsed.GetRequiredValue(server), parsed.GetRequiredValue(topic), ct).ConfigureAwait(false));
        return new Command("restore", "Observe a restored ntfy installation.") { verify };
    }
}
