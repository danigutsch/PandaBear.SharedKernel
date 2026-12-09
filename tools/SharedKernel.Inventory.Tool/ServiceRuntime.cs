using System.Globalization;
using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares Docker's actual mount sources and published sockets with the declared placement.</summary>
internal static class ServiceRuntime
{
    /// <summary>Reads selected, non-secret Docker inspect fields.</summary>
    internal static async Task<bool> Matches(IProcessRunner observer, InventoryHost host, InventoryService service, string container, CancellationToken token, string? member = null)
    {
        if (service is SyncthingService && !await RunsAsPeer(observer, container, token).ConfigureAwait(false))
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
            if (!ServiceNetworkObservation.Matches(membership.RootElement, host.Management!.Project, service))
            {
                return false;
            }

            using var storage = JsonDocument.Parse(mounts);
            using var published = JsonDocument.Parse(ports);
            Dictionary<string, (string Source, bool Writable)> expectedMounts = new(StringComparer.Ordinal);
            Dictionary<string, (string Address, string Port)> expectedPorts = new(StringComparer.Ordinal);
            Layout(host, service, expectedMounts, expectedPorts, member ?? service.Id);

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

    private static async Task<bool> RunsAsPeer(IProcessRunner observer, string container, CancellationToken token)
    {
        var user = await ServiceGuest.Read(observer, "/usr/bin/docker", ["inspect", "--format", "{{.Config.User}}", container], token).ConfigureAwait(false);
        return user.IsSuccess && user.Value == "1000:1000";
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

    private static void Layout(InventoryHost host, InventoryService service, Dictionary<string, (string Source, bool Writable)> mounts,
        Dictionary<string, (string Address, string Port)> ports, string member)
    {
        switch (service)
        {
            case ForgejoService forge:
                mounts.Add("/var/lib/gitea", (forge.StorageRoot + "/data", true));
                mounts.Add("/etc/gitea", (forge.StorageRoot + "/config", true));
                ports.Add("3000/tcp", Binding(host, forge.HttpNetwork, forge.HttpPort));
                if (forge.Ssh is { } ssh)
                {
                    ports.Add("2222/tcp", Binding(host, ssh.Network, ssh.Port));
                }

                break;
            case PaperlessService archive:
                PaperlessRuntime.Mounts(archive, member, mounts);
                if (member == archive.Id)
                {
                    AddHttp(archive.Http, "8000/tcp");
                }

                break;
            case PostgresService:
                mounts.Add("/var/lib/postgresql", (service.StorageRoot, true));
                break;
            case VictoriaMetricsService metrics:
                mounts.Add("/victoria-metrics-data", (metrics.StorageRoot, true));
                if (metrics.Scrape is { } scrape)
                {
                    var configuration = host.Management!.StateRoot + "/" + MetricsScrapeFiles.PublishedDirectory(scrape);
                    mounts.Add("/etc/prometheus/scrape.yml", (configuration + "/scrape.yml", false));
                    mounts.Add("/etc/victoriametrics/targets", (configuration + "/targets", false));
                }

                AddHttp(metrics.Http, "8428/tcp");
                break;
            case VictoriaLogsService logs:
                mounts.Add("/victoria-logs-data", (logs.StorageRoot, true));
                AddHttp(logs.Http, "9428/tcp");
                break;
            case AuthentikService identity:
                mounts.Add("/data", (identity.StorageRoot + "/data", true));
                mounts.Add("/templates", (identity.StorageRoot + "/templates", true));
                mounts.Add("/certs", (identity.StorageRoot + "/certs", false));
                mounts.Add("/blueprints/local", (host.Management!.StateRoot + "/" + AuthentikBlueprintFiles.PublishedDirectory(identity) + "/blueprints", false));
                if (member == identity.Id)
                {
                    AddHttp(identity.Http, "9000/tcp");
                }

                break;
            case SyncthingService sync:
                mounts.Add("/var/syncthing", (sync.StorageRoot, true));
                ports.Add("22000/tcp", Binding(host, sync.SyncNetwork, sync.SyncPort));
                break;
            case RestServerService rest:
                mounts.Add("/data", (rest.StorageRoot, true));
                AddHttp(rest.Http, "8000/tcp");
                break;
            default:
                throw new ArgumentException("The selected service has no native runtime layout.", nameof(service));
        }

        void AddHttp(ServiceHttpEndpoint? http, string port)
        {
            if (http is not null)
            {
                ports.Add(port, Binding(host, http.Network, http.Port));
            }
        }
    }

    private static (string Address, string Port) Binding(InventoryHost host, string network, int port) =>
        (host.Addresses.Single(entry => entry.NetworkId == network).Value, port.ToString(CultureInfo.InvariantCulture));
}
