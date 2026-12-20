using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Registers the restore drill commands and routes them to the shared appliance runner.</summary>
internal static class HomeAssistantRestoreCommandLine
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);

    /// <summary>Builds the <c>restore</c> group with the upload verb and the confirmation verb.</summary>
    public static Command Create(HomeAssistantAppliance appliance)
    {
        var group = new Command("restore", "Prove that an archive restored from the off-box repository is one that the appliance accepts and lists.");
        var site = new SiteOption(SiteDescription);
        var root = new Option<string>("--archive-root") { Required = true, Description = "Directory that the restore wrote the repository's archives to; the newest .tar is used." };
        var verify = new Command("verify", "Check the newest archive locally, then upload it to the declared agent without touching what is running.") { site, root };
        verify.SetAction(async (args, ct) => await appliance.Run(args.InvocationConfiguration, args.GetRequiredValue(site), static declared => declared.Restore is not null,
            "Home Assistant did not accept the archive.", async (context, token) => await new HomeAssistantRestoreVerification(context).Execute(args.GetRequiredValue(root), token).ConfigureAwait(false), ct, Limit).ConfigureAwait(false));
        group.Subcommands.Add(verify);

        var confirmSite = new SiteOption(SiteDescription);
        var id = new Argument<string>("backup-id") { Description = "The backup_id that the upload reported." };
        var remove = new Option<bool>("--remove-drill-copy") { Description = "Delete the backup afterwards, but only when the declared agent is the only location that holds it." };
        var confirm = new Command("confirm", "Require the appliance to list the uploaded backup at the declared agent.") { confirmSite, id, remove };
        confirm.SetAction(async (args, ct) => await appliance.Run(args.InvocationConfiguration, args.GetRequiredValue(confirmSite), static declared => declared.Restore is not null,
            "Home Assistant did not confirm the backup.", async (context, token) => await new HomeAssistantRestoreConfirmation(context).Execute(args.GetRequiredValue(id), args.GetValue(remove), token).ConfigureAwait(false), ct).ConfigureAwait(false));
        group.Subcommands.Add(confirm);
        return group;
    }

    private const string SiteDescription = "Private versioned site declaration with the owner, credential reference and restore section.";
}
