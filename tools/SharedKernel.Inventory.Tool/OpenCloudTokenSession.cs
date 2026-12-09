using System.Net.Http.Headers;

namespace SharedKernel.Inventory.Tool;

/// <summary>An open transport together with the administrator credential and the minter built on it.</summary>
internal sealed class OpenCloudTokenSession : IDisposable
{
    private readonly HttpClient http;

    /// <summary>Opens a non-redirecting client on the host's transport and builds the clients that use it.</summary>
    internal OpenCloudTokenSession(OpenCloudHost host, OpenCloudTokenSite site, OpenCloudSwitchRunner switches, string adminToken, TimeSpan timeout)
    {
        http = new HttpClient(host.Transport()) { Timeout = Timeout.InfiniteTimeSpan };
        Api = new OpenCloudAppTokenApi(http, site.Server, timeout);
        Minter = new OpenCloudMinter(switches, Api);
        Admin = OpenCloudCredentials.Basic(site.AdminUser, adminToken);
    }

    /// <summary>Gets the client that other requests of the run share.</summary>
    internal HttpClient Http => http;

    /// <summary>Gets the app-token service client.</summary>
    internal OpenCloudAppTokenApi Api { get; }

    /// <summary>Gets the impersonated mint.</summary>
    internal OpenCloudMinter Minter { get; }

    /// <summary>Gets the administrator's Basic credential.</summary>
    internal AuthenticationHeaderValue Admin { get; }

    /// <summary>Releases the client and its transport.</summary>
    public void Dispose() => http.Dispose();
}
