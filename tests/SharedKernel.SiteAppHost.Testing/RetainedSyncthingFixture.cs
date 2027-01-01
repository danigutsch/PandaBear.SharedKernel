using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Builds a previously running native peer without ever exporting its private device key.</summary>
internal sealed class RetainedSyncthingFixture(SyncthingRuntime runtime, string root, string files, string password)
{
    /// <summary>Existing native database, credential and configuration root.</summary>
    public string Root { get; } = root;
    /// <summary>Independent persistent synchronized content root.</summary>
    public string Files { get; } = files;
    /// <summary>Test-only native GUI credential.</summary>
    public string Password { get; } = password;

    /// <summary>Enrolls, shuts down, publishes and starts the retained third peer once for every borrower of the shared service host.</summary>
    /// <exception cref="InvalidDataException">The synthetic service declaration is invalid.</exception>
    /// <exception cref="InvalidOperationException">The fixture accepted a mismatched native input or started without an explicit profile.</exception>
    public static async Task Prepare(SyncthingRuntime runtime, string directory, SyntheticSyncIdentity peer, CancellationToken ct)
    {
        Directory.CreateDirectory(directory);
        var previous = await Create(runtime, ct);
        var (identity, xml, file) = await previous.Enroll(peer.DeviceId, ct);
        await File.WriteAllTextAsync(Path.Join(directory, "review.xml"), xml, ct);
        var (gui, transfer) = AvailablePorts();
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(xml)));
        var yaml = previous.Site(identity, peer.DeviceId, digest, gui, transfer);
        var parsed = InventoryYamlReader.Read(yaml);
        if (parsed.IsFailure || parsed.Value.Services.Single() is not RetainedSyncthingService service)
        {
            throw new InvalidDataException("The synthetic retained service declaration is invalid.");
        }

        var wrongHash = await previous.Admission(service with { ConfigSha256 = new string('0', 64) }, ct);
        var wrongDevice = await previous.Admission(service with { DeviceId = peer.DeviceId }, ct);
        if (wrongHash != 65 || wrongDevice != 65)
        {
            throw new InvalidOperationException("The retained fixture accepted a mismatched native input.");
        }

        var files = await previous.Run("cd /var/syncthing/config; sha256sum config.xml cert.pem key.pem", new Dictionary<string, string>(), ct);
        var published = Path.Join(directory, "published");
        await SyncthingTestSite.Publish(published, yaml, "retained", ct, directory);
        string[] selection = ["compose", "--project-name", runtime.Network + "-retained", "--file", Path.Join(published, "docker-compose.yaml")];
        var defaultServices = await runtime.Run([.. selection, "config", "--services"], null, ct);
        var selected = await runtime.Run([.. selection, "--profile", "app", "config", "--services"], null, ct);
        if (!string.IsNullOrWhiteSpace(defaultServices) || selected.Trim() != service.Id)
        {
            throw new InvalidOperationException("The retained writer requires explicit profile selection.");
        }

        var container = await runtime.Start("retained", published, new Dictionary<string, string>(), ct, retained: true);
        await SyncthingQuicSender.Start(runtime, peer, identity, transfer, ct);
        var receipt = new JsonObject
        {
            ["password"] = previous.Password,
            ["identity"] = identity,
            ["original"] = files,
            ["file"] = file,
            ["container"] = container,
        };
        await File.WriteAllTextAsync(Path.Join(directory, "custody.json"), receipt.ToJsonString(), ct);
    }

    /// <summary>Allocates independent disposable native and content volumes.</summary>
    public static async Task<RetainedSyncthingFixture> Create(SyncthingRuntime runtime, CancellationToken ct) =>
        new(runtime, await runtime.Storage("native", ct), await runtime.Storage("content", ct), Convert.ToHexString(RandomNumberGenerator.GetBytes(24)));

    /// <summary>Starts and shuts down the old peer before returning its final reviewed XML and content witness.</summary>
    public async Task<(string Identity, string Xml, string FileDigest)> Enroll(string peer, CancellationToken ct)
    {
        var generate = """
            mkdir -p /var/syncthing/config /synchronized/incoming
            printf '%s\n' "$PASSWORD" | syncthing generate --home=/var/syncthing/config --gui-user=custodian --gui-password=- >/dev/null 2>&1
            syncthing device-id --home=/var/syncthing/config
            cat /var/syncthing/config/config.xml
            """;
        var generated = await Run(generate, new Dictionary<string, string> { ["PASSWORD"] = Password }, ct);
        var id = generated[..generated.IndexOf('\n', StringComparison.Ordinal)].Trim();
        var config = XElement.Parse(generated[(generated.IndexOf('\n', StringComparison.Ordinal) + 1)..]);
        config.Elements("folder").Remove();
        config.AddFirst(new XElement("folder", new XAttribute("id", "collected"), new XAttribute("path", "/synchronized/incoming"),
            new XAttribute("type", "receiveonly"), Member(id), Member(peer), new XElement("versioning", new XAttribute("type", "simple"))));
        config.Add(new XElement("device", new XAttribute("id", peer), new XElement("address", "dynamic")));
        var options = config.Element("options")!;
        options.Elements("listenAddress").Remove();
        options.Add(new XElement("listenAddress", "tcp://0.0.0.0:22000"), new XElement("listenAddress", "quic://0.0.0.0:22000"));
        foreach (var option in new[] { "localAnnounceEnabled", "globalAnnounceEnabled", "relaysEnabled", "natEnabled" })
        {
            options.SetElementValue(option, "false");
        }

        var seed = """
            set -eu
            unset STHOMEDIR
            printf '%s' "$CONFIG" | base64 -d > /var/syncthing/config/config.xml
            unset CONFIG
            mkdir -p /synchronized/incoming/.stfolder
            printf 'retained fixture bytes' > /synchronized/incoming/kept
            syncthing serve --home=/var/syncthing/config --no-restart --no-browser --no-upgrade >/dev/null 2>&1 &
            native=$!
            trap 'kill "$native" 2>/dev/null || true' EXIT
            for attempt in $(seq 1 40); do
              curl -fsS --max-time 1 -o /dev/null http://127.0.0.1:8384/rest/noauth/health 2>/dev/null && break
              sleep 1
            done
            curl -fsS --max-time 2 -o /dev/null http://127.0.0.1:8384/rest/noauth/health
            kill -TERM "$native"
            wait "$native"
            test -s /var/syncthing/config/index-v2/main.db
            sha256sum /synchronized/incoming/kept
            cat /var/syncthing/config/config.xml
            """;
        var seeded = await Run(seed, new Dictionary<string, string> { ["CONFIG"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(config.ToString())) }, ct);
        return (id, seeded[(seeded.IndexOf('\n', StringComparison.Ordinal) + 1)..], seeded[..64]);
    }

    /// <summary>Runs a network-isolated observation against only this fixture's volumes.</summary>
    public async Task<string> Run(string script, IReadOnlyDictionary<string, string> environment, CancellationToken ct) =>
        await runtime.Run(["run", "--rm", "--network=none", "--user", "1000:1000", "--volume", Root + ":/var/syncthing", "--volume", Files + ":/synchronized",
            .. environment.Keys.SelectMany(key => new[] { "--env", key }), "--entrypoint", "/bin/sh", SyncthingComposeProfile.Image, "-eu", "-c", script], environment, ct);

    /// <summary>Observes the native admission guard directly before the retained peer starts.</summary>
    public async Task<int> Admission(RetainedSyncthingService service, CancellationToken ct)
    {
        var result = await runtime.Execute(["run", "--rm", "--network=none", "--user", "1000:1000", "--volume", Root + ":/var/syncthing",
            "--volume", Files + ":/synchronized", "--entrypoint", "/bin/sh", SyncthingComposeProfile.Image,
            .. RetainedSyncthingProfile.Arguments(service, compose: false)], null, ct);
        return result.ExitCode;
    }

    private static XElement Member(string id) => new("device", new XAttribute("id", id));

    /// <summary>Observes the native public health response during startup.</summary>
    public static async Task<bool> Healthy(HttpClient client, CancellationToken ct)
    {
        try
        {
            var response = await client.GetStringAsync(new Uri("rest/noauth/health", UriKind.Relative), ct);
            return JsonNode.Parse(response)?["status"]?.GetValue<string>() == "OK";
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    private static (int Gui, int Transfer) AvailablePorts()
    {
        using var gui = new TcpListener(IPAddress.Loopback, 0);
        using var transfer = new TcpListener(IPAddress.Loopback, 0);
        gui.Start();
        transfer.Start();
        return (((IPEndPoint)gui.LocalEndpoint).Port, ((IPEndPoint)transfer.LocalEndpoint).Port);
    }

    /// <summary>Builds site YAML bound to these existing test-owned directories and original identity.</summary>
    public string Site(string identity, string peer, string digest, int gui, int transfer) => $$"""
        schemaVersion: 1
        networks: [{id: transport}]
        roles: []
        hosts:
          - id: retained
            roles: []
            addresses: [{network: transport, value: 127.0.0.1}]
            hardwareFacts: {}
        services:
          - id: retained-sync
            type: syncthing-retained
            host: retained
            storageRoot: {{Root}}
            contentRoot: {{Files}}
            contentTarget: /synchronized
            deviceId: {{identity}}
            reviewedConfig: {path: review.xml, sha256: {{digest}}}
            gui: {network: transport, port: {{gui}}}
            guiUser: custodian
            syncNetwork: transport
            syncPort: {{transfer}}
            folders:
              - id: collected
                directory: incoming
                mode: receiveonly
                devices: [{{peer}}]
        """;
}
