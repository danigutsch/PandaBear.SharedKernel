using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the running native device identity, per-folder ACLs, peer routes and private discovery settings.</summary>
internal static class SyncthingReadback
{
    /// <summary>Checks the effective native state using the peer's container-local authenticated control plane.</summary>
    internal static async Task<bool> Check(IProcessRunner observer, SyncthingService service, string container, CancellationToken token)
    {
        async Task<ProcessOutput> Query(params string[] args) =>
            await observer.Run(HostCommandLine.Command("/usr/bin/docker",
                ["exec", container, "syncthing", "cli", "--home=/dev/shm/site-syncthing", .. args]), null, token).ConfigureAwait(false);

        var system = await Query("show", "system").ConfigureAwait(false);
        if (!HasIdentity(system, service.Identity.DeviceId))
        {
            return false;
        }

        foreach (var (arguments, expected) in Checks(service))
        {
            var response = await Query(arguments).ConfigureAwait(false);
            if (response.ExitCode != 0 || !response.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Order(StringComparer.Ordinal).SequenceEqual(expected.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasIdentity(ProcessOutput response, string id)
    {
        try
        {
            return response.ExitCode == 0 && JsonNode.Parse(response.StandardOutput) is JsonObject system
                && system["myID"] is JsonValue value && value.TryGetValue<string>(out var actual) && actual == id;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static IEnumerable<(string[] Arguments, string[] Expected)> Checks(SyncthingService service)
    {
        yield return (["config", "devices", "list"], [service.Identity.DeviceId, .. service.Peers.Select(peer => peer.DeviceId)]);
        yield return (["config", "folders", "list"], [.. service.Folders.Select(folder => folder.Id)]);
        yield return (["config", "gui", "raw-address", "get"], ["127.0.0.1:8384"]);
        yield return (["config", "options", "raw-listen-addresses", "list"], ["0"]);
        yield return (["config", "options", "raw-listen-addresses", "0", "get"], ["tcp://0.0.0.0:22000"]);
        foreach (var option in new[] { "local-ann-enabled", "global-ann-enabled", "relays-enabled", "natenabled" })
        {
            yield return (["config", "options", option, "get"], ["false"]);
        }

        foreach (var peer in service.Peers)
        {
            yield return (["config", "devices", peer.DeviceId, "addresses", "list"], ["0"]);
            yield return (["config", "devices", peer.DeviceId, "addresses", "0", "get"], [peer.Address]);
        }

        foreach (var folder in service.Folders)
        {
            yield return (["config", "folders", folder.Id, "path", "get"], ["/var/syncthing/files/" + folder.Directory]);
            yield return (["config", "folders", folder.Id, "type", "get"], [folder.NativeMode]);
            yield return (["config", "folders", folder.Id, "devices", "list"], [service.Identity.DeviceId, .. folder.Devices]);
        }
    }
}
