using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Qualifies the service planner for a multi-container identity declaration and its dormant writer profile.</summary>
public sealed class IdentityGuestTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Starting_an_identity_placement_obeys_the_native_writer_profile(bool standby, bool existingWorker)
    {
        var site = ServiceArtifactFixture.Site();
        var database = site.Services.OfType<PostgresService>().ShouldHaveSingleItem();
        var identity = new AuthentikService("identity", database.Host, "/srv/test/identity", database.Id,
            new("lan", 9000), new Uri("https://id.example.invalid"), new("admin@example.invalid", "operator-example", new("sign", "vault.yaml#sign"), [], [], []))
        {
            StandbySystemIdentifier = standby ? "123456789" : null
        };
        var observer = ScriptedProcessRunner.Answering(run => run.FileName == "/bin/sh" ? new(0, "digest\ncredentials\n-\ndigest:credentials")
            : new(0, existingWorker ? "0123456789ab|identity-worker" : ""));
        var images = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [database.Id] = "postgres",
            [identity.Id] = "authentik",
            [identity.Id + "-worker"] = "authentik"
        };
        if (standby)
        {
            images.Add(identity.Id + "-cache", "valkey");
        }

        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), [], "digest", images, "credentials");
        var result = await ServiceObservation.Read(site.Hosts[0], observer, inputs, [database, identity], TestContext.Current.CancellationToken);

        var observation = result.ShouldBeSuccess();
        observation.Changes.ShouldContain("start service " + database.Id);
        observation.ExtraMembers.ShouldBe(existingWorker);
        observation.Changes.Contains("start service identity", StringComparer.Ordinal).ShouldBe(!standby);
        observation.Changes.Contains("start service identity-worker", StringComparer.Ordinal).ShouldBe(!standby);
        observation.Changes.ShouldNotContain("start service identity-cache");
        if (existingWorker)
        {
            observation.Changes.ShouldContain("review removal or relocation of service identity-worker");
        }
    }

    [Fact]
    public async Task Healthy_writers_without_the_declared_OIDC_provider_do_not_verify()
    {
        var site = ServiceArtifactFixture.Site();
        var host = site.Hosts[0];
        var address = host.Addresses[0];
        var identity = new AuthentikService("identity", host.Id, "/srv/test/identity", "store",
            new(address.NetworkId, 9000), new Uri("https://id.example.invalid"), new("admin@example.invalid", "operator-example", new("sign", "vault.yaml#sign"), [], [],
                [new("notebook", "notebook", new Uri("https://notebook.example.invalid/callback"))]));
        var observer = ScriptedProcessRunner.Answering(run =>
        {
            if (run.FileName == "/bin/sh")
            {
                return new(0, "digest\ncredentials\n-\ndigest:credentials");
            }

            var args = run.Arguments;
            if (run.FileName == "/usr/bin/curl")
            {
                return new(0, "{}");
            }

            if (args[0] == "ps")
            {
                return new(0, "0123456789ab|identity\n1123456789ab|identity-worker");
            }

            if (args[0] == "image")
            {
                return new(0, "sha");
            }

            if (!args[2].Contains(".Mounts", StringComparison.Ordinal))
            {
                return new(0, "authentik|sha|running|healthy|unless-stopped");
            }

            var configuration = host.Management!.StateRoot + "/" + AuthentikBlueprintFiles.PublishedDirectory(identity) + "/blueprints";
            var mounts = new[]
            {
                new { Type = "bind", RW = true, Destination = "/data", Source = identity.StorageRoot + "/data" },
                new { Type = "bind", RW = true, Destination = "/templates", Source = identity.StorageRoot + "/templates" },
                new { Type = "bind", RW = false, Destination = "/certs", Source = identity.StorageRoot + "/certs" },
                new { Type = "bind", RW = false, Destination = "/blueprints/local", Source = configuration }
            };
            var ports = args[^1] == "0123456789ab" ? "{\"9000/tcp\":[{\"HostIp\":\"" + address.Value + "\",\"HostPort\":\"9000\"}]}" : "{}";
            return new(0, System.Text.Json.JsonSerializer.Serialize(mounts) + "\n" + ports + "\n{\"site_aspire\":{}}");
        });
        var images = new Dictionary<string, string>(StringComparer.Ordinal) { [identity.Id] = "authentik", [identity.Id + "-worker"] = "authentik" };
        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), [], "digest", images, "credentials");

        var result = await ServiceObservation.Read(host, observer, inputs, [identity], TestContext.Current.CancellationToken);

        var observation = result.ShouldBeSuccess();
        observation.Changes.ShouldHaveSingleItem().ShouldBe("restore OIDC discovery for identity");
        observation.Recreate.ShouldBeEmpty();
    }
}
