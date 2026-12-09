using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Confirms that the appliance lists the archive that the drill uploaded at the agent it wrote to; the status of an upload only proves that a request could be read.</summary>
internal sealed class HomeAssistantRestoreConfirmation(HomeAssistantContext context)
{
    /// <summary>Looks for the backup at the declared agent and, when asked, removes the drill's own copy only if no other location holds the backup.</summary>
    /// <exception cref="InvalidDataException">The login failed or the appliance refused a command.</exception>
    internal async Task<int> Execute(string backupId, bool remove, CancellationToken ct)
    {
        var restore = context.Site.Restore!;
        if (!HomeAssistantRestoreArchive.IsIdentifier(backupId))
        {
            await context.Output.WriteLineAsync("The backup identifier is not usable.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var token = await context.Api.Login(context.Credential(context.Site.PasswordRef), ct).ConfigureAwait(false);
        var session = await HomeAssistantSession.Open(context.Site, token, ct).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            var before = await HomeAssistantBackups.Locations(session, backupId, ct).ConfigureAwait(false);
            var refusal = before is null ? $"{backupId} is not listed: the endpoint answering is not the proof, the appliance holding a restorable archive is."
                : !before.Contains(restore.AgentId) ? $"{backupId} is not listed at {restore.AgentId}: the upload landed nowhere, which core records as a per-agent failure rather than an error."
                : remove && before.Count > 1 ? $"{backupId} is also held by another location and core's delete removes a backup from every location, so nothing was deleted; a scoped delete needs the supervisor."
                : null;
            if (refusal is not null)
            {
                await context.Output.WriteLineAsync(refusal.AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            return remove ? await Remove(session, backupId, restore.AgentId, ct).ConfigureAwait(false) : await Report($"OK {backupId}: Home Assistant lists it at {restore.AgentId}; the drill's copy was left in place.", ct).ConfigureAwait(false);
        }
    }

    private async Task<int> Remove(HomeAssistantSession session, string backupId, string agentId, CancellationToken ct)
    {
        await HomeAssistantBackups.Delete(session, backupId, ct).ConfigureAwait(false);
        var after = await HomeAssistantBackups.Locations(session, backupId, ct).ConfigureAwait(false) ?? [];
        return after.Contains(agentId)
            ? await Fail($"The drill's copy of {backupId} is still on {agentId}: the delete reported no error and removed nothing, so every run leaves one behind.", ct).ConfigureAwait(false)
            : await Report(string.Create(CultureInfo.InvariantCulture, $"OK {backupId}: Home Assistant listed it and the drill's copy on {agentId} was removed."), ct).ConfigureAwait(false);
    }

    private async Task<int> Report(string line, CancellationToken ct)
    {
        await context.Output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private async Task<int> Fail(string line, CancellationToken ct)
    {
        await context.Output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        return 1;
    }
}
