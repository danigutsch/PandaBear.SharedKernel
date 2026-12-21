using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, reconciles and verifies the four native onboarding steps and the declared location.</summary>
internal sealed class HomeAssistantReconciliation(HomeAssistantApi api, HomeAssistantSite site, Func<HomeAssistantSite, string, bool, CancellationToken, Task> owner)
{
    /// <summary>Reads the appliance, reports pending work and, for <c>apply</c>, completes and independently confirms it.</summary>
    /// <exception cref="ReadbackMismatchException">The fresh owner readback still shows pending onboarding or location drift.</exception>
    public async Task<int> Execute(TextWriter output, string password, string verb, CancellationToken ct)
    {
        var pending = await api.Pending(ct).ConfigureAwait(false);
        var newOwner = pending?.Contains("user") == true;
        if (newOwner && verb != "apply")
        {
            await output.WriteLineAsync(("Pending onboarding: " + string.Join(", ", HomeAssistantApi.Steps.Where(pending!.Contains)) + ". Location awaits owner creation.").AsMemory(), ct).ConfigureAwait(false);
            return verb == "plan" ? 0 : 1;
        }

        var token = newOwner ? await api.CreateOwner(password, ct).ConfigureAwait(false) : await api.Login(password, ct).ConfigureAwait(false);
        await owner(site, token, false, ct).ConfigureAwait(false);
        var drift = await Drift(api, site.Location, token, pending is null, ct).ConfigureAwait(false);
        if ((pending is null || pending.Count == 0) && drift.Length == 0)
        {
            await output.WriteLineAsync("No changes.".AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        if (verb != "apply")
        {
            var changes = HomeAssistantApi.Steps.Where(step => pending?.Contains(step) == true).Concat(drift);
            await output.WriteLineAsync(("Pending: " + string.Join(", ", changes)).AsMemory(), ct).ConfigureAwait(false);
            return verb == "plan" ? 0 : 1;
        }

        foreach (var step in HomeAssistantApi.Steps.Skip(1).Where(step => pending?.Contains(step) == true))
        {
            await api.Complete(step, token, ct).ConfigureAwait(false);
        }
        if (drift.Length > 0)
        { await owner(site, token, true, ct).ConfigureAwait(false); }

        var readback = await api.Login(password, ct).ConfigureAwait(false);
        await owner(site, readback, false, ct).ConfigureAwait(false);
        var remaining = await api.Pending(ct).ConfigureAwait(false);
        var unconfirmed = remaining?.Count > 0;
        if (!unconfirmed)
        {
            var readbackDrift = await Drift(api, site.Location, readback, remaining is null, ct).ConfigureAwait(false);
            unconfirmed = readbackDrift.Length > 0;
        }

        if (unconfirmed)
        {
            throw new ReadbackMismatchException("Independent owner readback did not confirm the change.");
        }

        await output.WriteLineAsync("Onboarding and location verified.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    /// <exception cref="InvalidDataException">A restarted appliance does not report the loaded onboarding component.</exception>
    private static async Task<string[]> Drift(HomeAssistantApi api, JsonObject desired, string token, bool requireComponent, CancellationToken ct)
    {
        var live = await api.Configuration(token, ct).ConfigureAwait(false);
        if (requireComponent && (live["components"] is not JsonArray components || !components.Any(node => (string?)node == "onboarding")))
        {
            throw new InvalidDataException("The onboarding view and component are unavailable.");
        }

        return [.. desired.Where(field => !JsonNode.DeepEquals(live[field.Key], field.Value)).Select(field => field.Key)];
    }
}
