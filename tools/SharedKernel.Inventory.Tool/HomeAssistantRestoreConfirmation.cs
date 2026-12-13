using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Confirms that the appliance lists the archive that the drill uploaded at the agent it wrote to; the status of an upload only proves that a request could be read.</summary>
internal sealed class HomeAssistantRestoreConfirmation(HomeAssistantContext context)
{
    /// <summary>Looks for the backup at the declared agent and, when asked, removes only the drill's own copy; a backup held elsewhere too is scoped to the appliance's local storage.</summary>
    /// <exception cref="InvalidDataException">The login failed or the appliance refused a command.</exception>
    internal async Task<int> Execute(string backupId, bool remove, CancellationToken ct)
    {
        var restore = context.Site.Restore!;
        if (!HomeAssistantRestoreArchive.IsIdentifier(backupId))
        {
            await context.Output.WriteLineAsync("The backup identifier is not usable.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var token = await context.Login(HomeAssistantRole.Administrator, ct).ConfigureAwait(false);
        var session = await HomeAssistantSession.Open(context.Site, token, HomeAssistantRole.Administrator, ct).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            var before = await HomeAssistantBackups.Locations(session, backupId, ct).ConfigureAwait(false);
            var refusal = before is null ? $"{backupId} is not listed: the endpoint answering is not the proof, the appliance holding a restorable archive is."
                : !before.Contains(restore.AgentId) ? $"{backupId} is not listed at {restore.AgentId}: the upload landed nowhere, which core records as a per-agent failure rather than an error."
                : remove && before.Count > 1 && restore.AgentId != HomeAssistantBackups.LocalAgent ? $"{backupId} is also held by another location and core's delete removes a backup from every location; only {HomeAssistantBackups.LocalAgent} can be deleted on its own, so nothing was deleted."
                : null;
            if (refusal is not null)
            {
                await context.Output.WriteLineAsync(refusal.AsMemory(), ct).ConfigureAwait(false);
                return before?.Contains(restore.AgentId) == true ? ToolExitCodes.NoResult : ToolExitCodes.Failed;
            }

            return remove ? await Remove(session, backupId, restore.AgentId, before!, ct).ConfigureAwait(false) : await Report($"OK {backupId}: Home Assistant lists it at {restore.AgentId}; the drill's copy was left in place.", ct).ConfigureAwait(false);
        }
    }

    private async Task<int> Remove(HomeAssistantSession session, string backupId, string agentId, IReadOnlyList<string> before, CancellationToken ct)
    {
        var scoped = before.Count > 1;
        try
        {
            await (scoped ? HomeAssistantBackups.DeleteLocal(session, backupId, ct) : HomeAssistantBackups.Delete(session, backupId, ct)).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            return await Fail($"The delete of {backupId} on {agentId} was refused or its outcome is unknown, and it was not retried: read the backup listing before running the drill again.", ct).ConfigureAwait(false);
        }

        var after = await HomeAssistantBackups.Locations(session, backupId, ct).ConfigureAwait(false) ?? [];
        var survivors = before.Where(location => location != agentId).ToArray();
        return after.Contains(agentId)
            ? await Fail($"The drill's copy of {backupId} is still on {agentId}: the delete reported no error and removed nothing, so every run leaves one behind.", ct).ConfigureAwait(false)
            : !after.SequenceEqual(survivors, StringComparer.Ordinal)
            ? await Fail($"After the delete {backupId} is held by [{string.Join(", ", after)}] where [{string.Join(", ", survivors)}] was expected: the listing is not what a delete scoped to {agentId} leaves, so check the backup's other locations before anything else.", ct).ConfigureAwait(false)
            : await Report(string.Create(CultureInfo.InvariantCulture, $"OK {backupId}: Home Assistant listed it and the drill's copy on {agentId} was removed{(survivors.Length == 0 ? "." : $"; still held by [{string.Join(", ", survivors)}].")}"), ct).ConfigureAwait(false);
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
