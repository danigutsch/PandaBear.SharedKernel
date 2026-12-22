using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Provides independently scripted native responses and captures credential-safe argument boundaries.</summary>
internal sealed class ScriptedDocker(params string[] responses) : IToolRunner, IDisposable
{
    private readonly Queue<string> _responses = new(responses);
    private readonly TemporaryDirectory _root = new();

    /// <summary>Gets the private directory that holds the compose artifact and every file the scenario writes.</summary>
    public string Root => _root.Path;

    /// <summary>Gets the native requests in the order issued.</summary>
    public List<ToolRequest> Requests { get; } = [];

    /// <summary>Gets copied standard input while the caller owns the original buffer.</summary>
    public List<string> Inputs { get; } = [];

    /// <summary>Opens a synthetic, fully declared Forgejo service and PostgreSQL instance.</summary>
    public RecoveryInstance Instance(string? managedProject = null)
    {
        var site = InventoryYamlReader.Read("""
            schemaVersion: 1
            networks: [{id: local}]
            roles: []
            hosts: [{id: host-a, roles: [], addresses: [{network: local, value: 192.0.2.11}], hardwareFacts: {}}]
            recipientGroups: [{id: holder, shared: false, admins: [], owners: [age1pz4srxz4yn6h4puyx9mgzk63pn4tuhyla67rrglluyqjnlhyz5sqx2vc4h]}]
            secrets: [{path: example.sops.yaml, recipientGroup: holder}]
            services:
              - {id: database, type: postgres, host: host-a, storageRoot: /mnt/db, databaseName: repos, passwordParameter: db-access, passwordSecret: example.sops.yaml#password}
              - {id: forge, type: forgejo, host: host-a, storageRoot: /mnt/forge, database: database, httpNetwork: local, httpPort: 8041, backup: {recipientGroup: holder, repository: owner/project, path: notes/readme, tokenSecret: example.sops.yaml#readOnly}}
            """).ShouldBeSuccess();
        if (managedProject is not null)
        {
            var host = site.Hosts[0] with
            {
                Management = new HostManagement(new ManagementSsh("local", 22, "owner", "trust/guest.pub", "OWNER_IDENTITY"), managedProject, "/home/owner/staging", "/var/lib/site-deployment")
            };
            site = site with { Hosts = [host] };
        }

        var compose = Path.Join(Root, "compose.yaml");
        File.WriteAllText(compose, "services: {}");
        var selected = RecoveryDeployment.Select(site, "host-a", "forge", "site-a", compose, "trusted");
        var docker = new RecoveryDocker(selected, this, Path.Join(Root, "docker"));
        return new(selected, docker, "abcdef000000", "abcdef111111", "abcdef222222", "123", TimeProvider.System);
    }

    /// <summary>Appends native responses after those given at construction.</summary>
    public void Respond(params string[] responses)
    {
        foreach (var response in responses)
        {
            _responses.Enqueue(response);
        }
    }

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();

    /// <inheritdoc />
    public Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        Inputs.Add(Encoding.UTF8.GetString(request.StandardInput.Span));
        var text = _responses.Dequeue();
        var exit = text == "native failure" ? 1 : 0;
        return Task.FromResult(new ToolResult(exit, SecretBytes.CopyOf(Encoding.UTF8.GetBytes(text)), "private-value-omitted"));
    }

    /// <inheritdoc />
    public Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException();
}
