using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery.Testing;

/// <summary>Creates one site-selected Compose project with its own PostgreSQL cluster and storage root.</summary>
internal sealed class RecoveryTestSite(string folder, string id, string project, int port)
{
    /// <summary>Gets the generated site YAML.</summary>
    public string Site => Path.Join(folder, "site.yaml");
    /// <summary>Gets the published Compose artifact.</summary>
    public string Compose => Path.Join(folder, "deployment", "docker-compose.yaml");
    /// <summary>Gets the stable native project name.</summary>
    public string Project { get; } = project;
    /// <summary>Gets the selected host name.</summary>
    public string Id { get; } = id;
    /// <summary>Gets the Forgejo service name.</summary>
    public string Forge => Id + "-forge";
    /// <summary>Gets the database service name.</summary>
    public string Database => Id + "-db";
    /// <summary>Gets the actual loopback Forgejo endpoint.</summary>
    public Uri Endpoint { get; } = new("http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture));
    private readonly string _password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly string _docker = PathExecutableResolver.Default.Resolve("docker");
    private readonly SystemToolRunner _runner = new(TimeSpan.FromMinutes(4));

    /// <summary>Allocates unique native project and port identities and publishes the selected site with the real AppHost.</summary>
    public static async Task<RecoveryTestSite> Publish(string parent, string name, string recipient, CancellationToken ct)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var folder = Directory.CreateDirectory(Path.Join(parent, name)).FullName;
        var site = new RecoveryTestSite(folder, name, "sitetrial" + Guid.NewGuid().ToString("N"), port);
        var document = $$"""
            schemaVersion: 1
            networks: [{id: loopback}]
            roles: []
            hosts: [{id: {{name}}, roles: [], addresses: [{network: loopback, value: 127.0.0.1}], hardwareFacts: {} }]
            recipientGroups: [{id: operators, shared: false, admins: [], owners: [{{recipient}}]}]
            secrets: [{path: fixture.sops.yaml, recipientGroup: operators}]
            services:
              - id: {{site.Database}}
                type: postgres
                host: {{name}}
                databaseName: app
                storageRoot: {{folder}}/pg
                passwordParameter: database-credential
                passwordSecret: fixture.sops.yaml#database
              - id: {{site.Forge}}
                type: forgejo
                host: {{name}}
                database: {{site.Database}}
                storageRoot: {{folder}}/forge
                httpNetwork: loopback
                httpPort: {{port}}
                externalUrl: https://forgejo.example.test/
                backup: {recipientGroup: operators, repository: example-owner/backup-check, path: README.md, tokenSecret: fixture.sops.yaml#readOnly}
            """;
        await File.WriteAllTextAsync(site.Site, document, ct);
        if (await SiteAppHost.AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", Path.GetDirectoryName(site.Compose)!, "--site", site.Site, "--site-host", name]) != 0)
        {
            throw new InvalidOperationException("The selected fixture site did not publish.");
        }

        return site;
    }

    /// <summary>Creates empty bind directories, applies the native Forgejo ownership and starts the source or a stopped restore target.</summary>
    public async Task Start(bool source, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.Join(folder, "forge", "data"));
        Directory.CreateDirectory(Path.Join(folder, "forge", "config"));
        Directory.CreateDirectory(Path.Join(folder, "pg"));
        var image = await ForgeImage(ct);
        await Run(ct, "run", "--rm", "--network", "none", "--user", "0", "--mount", "type=bind,src=" + Path.Join(folder, "forge") + ",dst=/site",
            "--entrypoint", "chown", image, "1000:1000", "/site/data", "/site/config");
        await ComposeCommand(ct, "up", "-d", Database);
        if (source)
        {
            await ComposeCommand(ct, "up", "-d", Forge);
        }
        else
        {
            await ComposeCommand(ct, "up", "--no-start", "--no-deps", Forge);
        }
    }

    /// <summary>Stops and removes only this project's disposable containers and native test directories.</summary>
    public async Task Stop(CancellationToken ct)
    {
        foreach (var service in new[] { Forge, Database })
        {
            var id = await ComposeCommand(ct, "ps", "--all", "--quiet", service);
            if (id.Length > 0)
            {
                try
                {
                    await Run(ct, "rm", "--force", id);
                }
                catch (InvalidOperationException)
                {
                    // WORKAROUND: A Docker-compatible runtime can report failure after removing an already stopped container.
                    // Accept that outcome only when the project independently reports the selected service as absent.
                    var remaining = await ComposeCommand(ct, "ps", "--all", "--quiet", service);
                    if (remaining.Length != 0)
                    {
                        throw;
                    }
                }
            }
        }

        await ComposeCommand(ct, "down", "--remove-orphans");
        var image = await ForgeImage(ct);
        await Run(ct, "run", "--rm", "--network", "none", "--user", "0", "--mount", "type=bind,src=" + folder + ",dst=/site",
            "--entrypoint", "rm", image, "-rf", "/site/pg", "/site/forge");
    }

    /// <summary>Runs a command against this stable Compose project.</summary>
    public async Task<string> ComposeCommand(CancellationToken ct, params string[] args) =>
        await Run(ct, ["compose", "--project-name", Project, "--file", Compose, .. args]);

    private async Task<string> ForgeImage(CancellationToken ct)
    {
        var images = await ComposeCommand(ct, "config", "--images", Forge);
        return images.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Single(item => item.StartsWith("codeberg.org/forgejo/forgejo@sha256:", StringComparison.Ordinal));
    }

    private async Task<string> Run(CancellationToken ct, params string[] args)
    {
        string[] publicEnvironment = ["HOME", "PATH", "USER", "XDG_RUNTIME_DIR", "DOCKER_CONFIG", "DOCKER_HOST", "DOCKER_CONTEXT"];
        var environment = publicEnvironment.Where(name => Environment.GetEnvironmentVariable(name) is not null).ToDictionary(name => name, name => Environment.GetEnvironmentVariable(name)!, StringComparer.Ordinal);
        environment["DATABASE_CREDENTIAL"] = _password;
        using var result = await _runner.Run(new ToolRequest(_docker, args, environment), ct);
        return result.ExitCode == 0 ? result.StandardOutput.RevealUtf8().Trim() : throw new InvalidOperationException($"Native fixture operation {args[0]} returned exit code {result.ExitCode}.");
    }
}
