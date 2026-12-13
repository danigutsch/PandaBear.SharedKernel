using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One declaration of each kind of service, and a readable form of what the pipeline expects of it.</summary>
internal static class DeployedServiceSamples
{
    /// <summary>Gets the managed host that the services are placed on.</summary>
    internal static InventoryHost Host { get; } = ServiceArtifactFixture.Site().Hosts[0];

    private static ServicePassword Password { get; } = new("password", "site.sops.yaml#password");

    /// <summary>Gets an active identity service.</summary>
    internal static AuthentikService Identity { get; } = new("identity", "host", "/srv/identity", "store", new("web", 9000), new Uri("https://id.example.test"),
        new("admin@example.test", "operator-example", new("sign", "vault.yaml#sign"), [], [], []));

    /// <summary>Gets the published scrape configuration of the metrics store.</summary>
    internal static MetricsScrapeConfiguration Scrape { get; } = new(new("scrape.yml", new string('a', 64)), [], []);

    /// <summary>Declares one service of a kind.</summary>
    internal static InventoryService Declared(string kind) => kind switch
    {
        "postgres" => new PostgresService("store", "host", "/srv/store", "repos", "db-pass", "site.sops.yaml#db"),
        "forgejo" => new ForgejoService("forge", "host", "/srv/forge", "store", "web", 8181),
        "forgejo-ssh" => new ForgejoService("forge", "host", "/srv/forge", "store", "web", 8181) { Ssh = new("web", "git.example.test", 2022) },
        "authentik" => Identity,
        "syncthing" => new SyncthingService("sync", "host", "/srv/sync", new("DEVICE", Password, Password), "web", 22081, [], []),
        "rest-server" => new RestServerService("rest", "host", "/srv/rest", []) { Http = new("web", 8100) },
        "victoria-metrics" => new VictoriaMetricsService("metrics", "host", "/srv/metrics", 30) { Scrape = Scrape, Http = new("web", 8428) },
        "victoria-logs" => new VictoriaLogsService("logs", "host", "/srv/logs", 14, 1_000_000_000, "readback", Password),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind.")
    };

    /// <summary>Lists the mounts and then the published ports that a process must have, each in name order.</summary>
    internal static string Describe(DeployedService service, string process)
    {
        var layout = new ServiceLayout(Host);
        service.Describe(process, layout);
        return string.Join(' ', layout.Mounts.OrderBy(mount => mount.Key, StringComparer.Ordinal).Select(mount => mount.Key + "=" + mount.Value.Source + (mount.Value.Writable ? ":rw" : ":ro"))
            .Concat(layout.Ports.OrderBy(port => port.Key, StringComparer.Ordinal).Select(port => port.Key + "=" + port.Value.Port)));
    }
}
