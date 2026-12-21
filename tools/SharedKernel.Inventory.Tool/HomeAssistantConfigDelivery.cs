namespace SharedKernel.Inventory.Tool;

/// <summary>Stages the declared HTTP settings, restarts the appliance when something needs it, confirms the trial and then reads everything again from a fresh login.</summary>
internal sealed class HomeAssistantConfigDelivery(HomeAssistantContext context, HomeAssistantConfigReader reader)
{
    /// <summary>Applies the pending work of a snapshot whose configuration the appliance has already accepted.</summary>
    /// <exception cref="InvalidDataException">The appliance refused a command, did not restart or did not come back.</exception>
    /// <exception cref="ReadbackMismatchException">The fresh readback still shows drift.</exception>
    public async Task Apply(HomeAssistantConfigSnapshot snapshot, bool restart, CancellationToken ct)
    {
        var token = await context.Login(HomeAssistantRole.Administrator, ct).ConfigureAwait(false);
        var restarting = await Stage(snapshot, token, ct).ConfigureAwait(false);
        // WHY: the restart is the appliance's own when it staged a trial.
        // Otherwise only a request or a published address that disagrees with what is stored justifies one, because a restart drops every automation and websocket to prove that nothing changed.
        var disagrees = snapshot.IngressStatus is { } status && !HomeAssistantIngress.Trusted(status);
        if (!restarting && (restart || disagrees))
        {
            await new HomeAssistantCore(context.Http, context.Site.Origin, token).Restart(ct).ConfigureAwait(false);
            restarting = true;
        }

        if (restarting)
        {
            await Settle(ct).ConfigureAwait(false);
            token = await context.Login(HomeAssistantRole.Administrator, ct).ConfigureAwait(false);
        }

        await Confirm(token, ct).ConfigureAwait(false);
        var readback = await reader.Read(await context.Login(HomeAssistantRole.Administrator, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        if (!readback.Valid || readback.Actions(reader.Settings).Count > 0)
        {
            throw new ReadbackMismatchException("Independent configuration readback did not confirm the change.");
        }
    }

    private async Task<bool> Stage(HomeAssistantConfigSnapshot snapshot, string token, CancellationToken ct)
    {
        if (!snapshot.Actions(reader.Settings).Contains(HomeAssistantConfigSnapshot.HttpSettings))
        {
            return false;
        }

        var session = await HomeAssistantSession.Open(context.Site, token, HomeAssistantRole.Administrator, ct).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            var restarting = await HomeAssistantHttpStore.Stage(session, HomeAssistantHttpStore.Payload(snapshot.Http.Stable, reader.Settings), ct).ConfigureAwait(false);
            await context.Output.WriteLineAsync("staged: http-settings".AsMemory(), ct).ConfigureAwait(false);
            return restarting;
        }
    }

    /// <exception cref="InvalidDataException">The appliance kept answering, so it is still running the configuration it had before, or it did not answer again.</exception>
    private async Task Settle(CancellationToken ct)
    {
        // WHY: proof that the restart began, taken before any verdict is read off the instance that is being replaced.
        if (!await reader.Ingress.Stopped(new Uri(context.Site.Origin, "/"), ct).ConfigureAwait(false))
        {
            throw new InvalidDataException("Home Assistant never stopped answering, so it did not restart.");
        }

        _ = await reader.Ingress.Answered(reader.Landing, ct).ConfigureAwait(false);
        await context.Output.WriteLineAsync("restarted: Home Assistant answers again".AsMemory(), ct).ConfigureAwait(false);
    }

    /// <summary>Confirms the trial once the appliance answers again. An unconfirmed trial is reverted with a second restart that would undo the whole run.</summary>
    private async Task Confirm(string token, CancellationToken ct)
    {
        var session = await HomeAssistantSession.Open(context.Site, token, HomeAssistantRole.Administrator, ct).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            // WHY: asked of the appliance rather than assumed from the earlier answer: promoting nothing is refused with an error.
            var store = await HomeAssistantHttpStore.Get(session, ct).ConfigureAwait(false);
            if (store.Pending is not null)
            {
                await HomeAssistantHttpStore.Confirm(session, ct).ConfigureAwait(false);
                await context.Output.WriteLineAsync("confirmed: http-settings".AsMemory(), ct).ConfigureAwait(false);
            }
        }
    }
}
