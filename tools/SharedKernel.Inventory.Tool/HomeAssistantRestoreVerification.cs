using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the archive that came back from the off-box repository and hands it to the appliance, which proves that the bytes are still an archive it accepts.</summary>
internal sealed class HomeAssistantRestoreVerification(HomeAssistantContext context)
{
    /// <summary>Checks the archive locally first, so that nothing is asked of the appliance for a file that cannot be a backup.</summary>
    /// <exception cref="InvalidDataException">No archive is there, or it is not a supervisor backup, or the login failed.</exception>
    internal async Task<int> Execute(string root, CancellationToken ct)
    {
        var restore = context.Site.Restore!;
        try
        {
            var archive = await HomeAssistantRestoreArchive.Read(HomeAssistantRestoreArchive.Newest(root), ct).ConfigureAwait(false);
            var token = await context.Api.Login(context.Credential(context.Site.PasswordRef), ct).ConfigureAwait(false);
            await new HomeAssistantBackups(context.Http, context.Site.Origin, token).Upload(archive.Path, restore.AgentId, ct).ConfigureAwait(false);
            await context.Output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"OK backup_id {archive.Slug} dated {archive.Date ?? "unknown"} was accepted by Home Assistant onto {restore.AgentId}").AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }
        catch (HttpRequestException ex)
        {
            await context.Output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Home Assistant refused the archive the repository returned (status {(int?)ex.StatusCode ?? 0}).").AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
        catch (InvalidDataException ex)
        {
            // Every message of this tool is a fixed sentence and never carries text from the appliance.
            await context.Output.WriteLineAsync(ex.Message.AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }
}
