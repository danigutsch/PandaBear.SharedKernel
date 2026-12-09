using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml.Tests;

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
            new("lan", 9000), new Uri("https://id.example.invalid"), new("admin@example.invalid", new("sign", "vault.yaml#sign"), [], [], []))
        {
            StandbySystemIdentifier = standby ? "123456789" : null
        };
        var observer = ScriptedProcessRunner.Answering(run => run.FileName == "/bin/sh" ? new(0, "digest\ncredentials")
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
}
