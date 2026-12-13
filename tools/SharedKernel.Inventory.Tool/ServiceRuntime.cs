using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares Docker's actual mount sources and published sockets with the declared placement.</summary>
internal static class ServiceRuntime
{
    /// <summary>Reads selected, non-secret Docker inspect fields.</summary>
    internal static async Task<bool> Matches(IProcessRunner observer, InventoryHost host, DeployedService service, string process, string container, CancellationToken token)
    {
        if (service.User is { } user && !await RunsAs(user, observer, container, token).ConfigureAwait(false))
        {
            return false;
        }

        var native = await ServiceGuest.Read(observer, "/usr/bin/docker", ["inspect", "--format", "{{json .Mounts}}\n{{json .HostConfig.PortBindings}}\n{{json .NetworkSettings.Networks}}", container], token).ConfigureAwait(false);
        if (native.IsFailure || native.Value.Split('\n') is not [var mounts, var ports, var networks])
        {
            return false;
        }

        try
        {
            using var membership = JsonDocument.Parse(networks);
            if (!ServiceNetworkObservation.Matches(membership.RootElement, host.Management!.Project, service.ExternalNetworks))
            {
                return false;
            }

            using var storage = JsonDocument.Parse(mounts);
            using var published = JsonDocument.Parse(ports);
            var expected = new ServiceLayout(host);
            service.Describe(process, expected);
            if (!MatchStorage(storage.RootElement, expected.Mounts))
            {
                return false;
            }

            if (published.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var binding in published.RootElement.EnumerateObject())
                {
                    if (!expected.Ports.Remove(binding.Name, out var port) || binding.Value.GetArrayLength() != 1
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

            return expected.Ports.Count == 0;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            return false;
        }
    }

    private static async Task<bool> RunsAs(string user, IProcessRunner observer, string container, CancellationToken token)
    {
        var configured = await ServiceGuest.Read(observer, "/usr/bin/docker", ["inspect", "--format", "{{.Config.User}}", container], token).ConfigureAwait(false);
        return configured.IsSuccess && configured.Value == user;
    }

    private static bool MatchStorage(JsonElement storage, Dictionary<string, (string Source, bool Writable)> mounts)
    {
        foreach (var item in storage.EnumerateArray())
        {
            if (item.GetProperty("Type").GetString() != "bind" || !mounts.Remove(item.GetProperty("Destination").GetString()!, out var mount)
                || item.GetProperty("Source").GetString() != mount.Source || item.GetProperty("RW").GetBoolean() != mount.Writable)
            {
                return false;
            }
        }

        return mounts.Count == 0;
    }
}
