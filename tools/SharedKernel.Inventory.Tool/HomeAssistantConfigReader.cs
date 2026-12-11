using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the appliance's configuration facts through the native routes and the published address.</summary>
internal sealed class HomeAssistantConfigReader(HomeAssistantContext context, HomeAssistantConfigurationSite configuration, JsonObject settings,
    IReadOnlyDictionary<string, string> deliveries, string? supplied)
{
    /// <summary>Gets the declared HTTP settings.</summary>
    internal JsonObject Settings => settings;

    /// <summary>Gets the client of the published address.</summary>
    internal HomeAssistantIngress Ingress { get; } = new(context.Http, context.Polling);

    /// <summary>Gets the address that answers when the appliance is back: the published one, or the appliance's own.</summary>
    internal Uri Landing => configuration.Ingress ?? new Uri(context.Site.Origin, "/");

    /// <summary>Reads the validity, the stored HTTP configurations, the supplied file and the published address in one pass.</summary>
    /// <exception cref="InvalidDataException">The appliance refused a read, the supplied file cannot be merged or the published address did not answer.</exception>
    internal async Task<HomeAssistantConfigSnapshot> Read(string token, CancellationToken ct)
    {
        var valid = await new HomeAssistantCore(context.Http, context.Site.Origin, token).CheckConfiguration(ct).ConfigureAwait(false);
        var session = await HomeAssistantSession.Open(context.Site, token, HomeAssistantRole.Administrator, ct).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            return new(valid, await HomeAssistantHttpStore.Get(session, ct).ConfigureAwait(false), FilesInStep(), await Published(ct).ConfigureAwait(false));
        }
    }

    /// <summary>Reads only the published address; a gateway that cannot reach the appliance, or no answer at all, proves nothing either way and stops the run.</summary>
    /// <exception cref="InvalidDataException">The address did not answer or its gateway could not reach the appliance.</exception>
    internal async Task<int?> Published(CancellationToken ct)
    {
        if (configuration.Ingress is null)
        {
            return null;
        }

        try
        {
            var status = await Ingress.Status(configuration.Ingress, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
            return HomeAssistantIngress.Unavailable(status) ? throw new InvalidDataException("The gateway could not reach the appliance.") : status;
        }
        catch (HttpRequestException)
        {
            throw new InvalidDataException("The published address did not answer.");
        }
    }

    private bool? FilesInStep() => supplied is null ? null : configuration.Region.Update(supplied, deliveries) is null;
}
