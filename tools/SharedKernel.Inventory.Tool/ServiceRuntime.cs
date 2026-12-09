using System.Globalization;
using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares Docker's actual mount sources and published sockets with the declared placement.</summary>
internal static class ServiceRuntime
{
    /// <summary>Reads selected, non-secret Docker inspect fields.</summary>
    internal static async Task<bool> Matches(IProcessRunner observer, InventoryHost host, InventoryService service, string container, CancellationToken token)
    {
        var native = await ServiceGuest.Read(observer, "/usr/bin/docker", ["inspect", "--format", "{{json .Mounts}}\n{{json .HostConfig.PortBindings}}", container], token).ConfigureAwait(false);
        if (native.IsFailure || native.Value.Split('\n') is not [var mounts, var ports])
        {
            return false;
        }

        try
        {
            using var storage = JsonDocument.Parse(mounts);
            using var published = JsonDocument.Parse(ports);
            Dictionary<string, string> expectedMounts = new(StringComparer.Ordinal);
            Dictionary<string, (string Address, string Port)> expectedPorts = new(StringComparer.Ordinal);
            if (service is ForgejoService forge)
            {
                expectedMounts.Add("/var/lib/gitea", forge.StorageRoot + "/data");
                expectedMounts.Add("/etc/gitea", forge.StorageRoot + "/config");
                expectedPorts.Add("3000/tcp", Binding(host, forge.HttpNetwork, forge.HttpPort));
                if (forge.Ssh is { } ssh)
                {
                    expectedPorts.Add("2222/tcp", Binding(host, ssh.Network, ssh.Port));
                }
            }
            else
            {
                expectedMounts.Add("/var/lib/postgresql", service.StorageRoot);
            }

            if (!MatchStorage(storage.RootElement, expectedMounts))
            {
                return false;
            }

            if (published.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var binding in published.RootElement.EnumerateObject())
                {
                    if (!expectedPorts.Remove(binding.Name, out var port) || binding.Value.GetArrayLength() != 1
                        || binding.Value[0].GetProperty("HostIp").GetString() != port.Address
                        || binding.Value[0].GetProperty("HostPort").GetString() != port.Port)
                    {
                        return false;
                    }
                }
            }
            else if (published.RootElement.ValueKind != JsonValueKind.Null)
            {
                return false;
            }

            return expectedPorts.Count == 0;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            return false;
        }
    }

    private static bool MatchStorage(JsonElement storage, Dictionary<string, string> expectedMounts)
    {
        foreach (var item in storage.EnumerateArray())
        {
            if (item.GetProperty("Type").GetString() != "bind" || !item.GetProperty("RW").GetBoolean()
                || !expectedMounts.Remove(item.GetProperty("Destination").GetString()!, out var source)
                || item.GetProperty("Source").GetString() != source)
            {
                return false;
            }
        }

        return expectedMounts.Count == 0;
    }

    private static (string Address, string Port) Binding(InventoryHost host, string network, int port) =>
        (host.Addresses.Single(entry => entry.NetworkId == network).Value, port.ToString(CultureInfo.InvariantCulture));
}
