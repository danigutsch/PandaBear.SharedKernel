using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Queries the guest's published socket for each client without transmitting commissioning credentials.</summary>
internal static class GuestIdentityReadback
{
    /// <summary>Checks issuer, authorization, token and key endpoints returned by the native identity service.</summary>
    internal static async Task<bool> Check(IProcessRunner observer, InventoryHost host, AuthentikService service, CancellationToken token)
    {
        var address = host.Addresses.Single(entry => entry.NetworkId == service.Http.Network).Value;
        foreach (var application in service.Identity.Applications)
        {
            var path = "/application/o/" + application.Slug + "/.well-known/openid-configuration";
            var url = new UriBuilder("http", address, service.Http.Port, path).Uri.AbsoluteUri;
            var response = await ServiceGuest.Read(observer, "/usr/bin/curl", ["--noproxy", "*", "--silent", "--fail", "--max-time", "8",
                "--max-filesize", "524288", "--header", "Host: " + service.ExternalUrl.Authority, "--header", "X-Forwarded-Proto: " + service.ExternalUrl.Scheme, url], token).ConfigureAwait(false);
            if (response.IsFailure || !Matches(response.Value, service.ExternalUrl, application.Slug))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Waits for the initial native blueprint reconciliation after explicitly applying a site.</summary>
    internal static async Task<bool> Wait(IProcessRunner observer, InventoryHost host, AuthentikService service, TimeProvider time, CancellationToken token)
    {
        var started = time.GetTimestamp();
        do
        {
            if (await Check(observer, host, service, token).ConfigureAwait(false))
            {
                return true;
            }

            await Task.Delay(TimeSpan.FromSeconds(5), time, token).ConfigureAwait(false);
        }
        while (time.GetElapsedTime(started) < TimeSpan.FromMinutes(3));

        return false;
    }

    private static bool Matches(string value, Uri origin, string slug)
    {
        try
        {
            using var json = JsonDocument.Parse(value);
            return AuthentikReadback.DiscoveryMatches(json.RootElement, origin, slug);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return false;
        }
    }
}
