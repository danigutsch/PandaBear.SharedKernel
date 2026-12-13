using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>A Forgejo server with its repositories and configuration.</summary>
internal sealed class DeployedForgejo(ForgejoService forge) : DeployedService(forge.Id, forge.StorageRoot, forge.ExternalNetworks)
{
    /// <inheritdoc />
    internal override string StorageKind => "forgejo";

    /// <inheritdoc />
    internal override void Describe(string process, ServiceLayout layout)
    {
        layout.Write("/var/lib/gitea", StorageRoot + "/data");
        layout.Write("/etc/gitea", StorageRoot + "/config");
        layout.Publish("3000/tcp", forge.HttpNetwork, forge.HttpPort);
        if (forge.Ssh is { } ssh)
        {
            layout.Publish("2222/tcp", ssh.Network, ssh.Port);
        }
    }

    /// <inheritdoc />
    internal override async Task<string?> Unready(IProcessRunner observer, InventoryHost host, string process, string container, CancellationToken token)
    {
        var ip = host.Addresses.Single(entry => entry.NetworkId == forge.HttpNetwork).Value;
        var url = new UriBuilder("http", ip, forge.HttpPort, "api/v1/version").Uri.AbsoluteUri;
        var response = await ServiceGuest.Read(observer, "/usr/bin/curl", ["--noproxy", "*", "--fail", "--silent", "--max-time", "10", url], token).ConfigureAwait(false);
        return response.IsSuccess && VersionAvailable(response.Value) ? null : "restore Forgejo API readiness for " + process;
    }

    private static bool VersionAvailable(string response)
    {
        try
        {
            using var json = JsonDocument.Parse(response);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("version", out var version)
                && version.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(version.GetString());
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
