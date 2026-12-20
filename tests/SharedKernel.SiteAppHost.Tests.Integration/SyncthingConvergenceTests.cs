using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Inventory.Tool;
using SharedKernel.SiteAppHost.Testing;

namespace SharedKernel.SiteAppHost.Tests.Integration;

/// <summary>Proves native two-way content convergence, rejected pairing, identity and database persistence.</summary>
public sealed class SyncthingConvergenceTests(SyncthingFixture fixture)
{
    [Fact]
    public async Task Published_peers_require_matching_pins_and_preserve_both_versions_across_replacement()
    {
        // Arrange
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = deadline.Token;
        var deployment = await fixture.Get(ct);
        var runtime = deployment.Runtime;
        var site = await File.ReadAllTextAsync(Path.Join(deployment.Root, "indigo", "site.yaml"), ct);
        var rejected = await File.ReadAllTextAsync(Path.Join(deployment.Root, "rejected-site.yaml"), ct);
        var declared = InventoryYamlReader.Read(site).ShouldBeSuccess().Services.Cast<SyncthingService>().ToArray();

        // Act
        var wrongPeer = InventoryYamlReader.Read(rejected).ShouldBeSuccess().Services.Cast<SyncthingService>().First();

        // Assert
        declared[0].Identity.DeviceId.ShouldNotBe(declared[1].Identity.DeviceId);
        await SyncthingObservation.Ready(runtime, deployment.First, declared[0].Identity.DeviceId, ct);
        await SyncthingObservation.Ready(runtime, deployment.Second, declared[1].Identity.DeviceId, ct);
        foreach (var (container, directory) in new[] { (deployment.First, "incoming"), (deployment.Second, "shared") })
        {
            await SyncthingObservation.Matches(runtime, container, directory + "/from-amber", "amber-version-one", ct);
            await SyncthingObservation.Matches(runtime, container, directory + "/from-indigo", "indigo-version-one", ct);
        }

        var amberVerified = await SyncthingReadback.Check(runtime, declared[0], deployment.First, ct);
        var indigoVerified = await SyncthingReadback.Check(runtime, declared[1], deployment.Second, ct);
        var untrusted = await SyncthingReadback.Check(runtime, wrongPeer, deployment.First, ct);
        amberVerified.ShouldBeTrue();
        indigoVerified.ShouldBeTrue();
        untrusted.ShouldBeFalse();

        var file = "readback-" + Guid.NewGuid().ToString("N");
        await SyncthingObservation.Write(runtime, deployment.First, "incoming/" + file, "amber-version-one", ct);
        await SyncthingObservation.Matches(runtime, deployment.Second, "shared/" + file, "amber-version-one", ct);
        await SyncthingObservation.Write(runtime, deployment.Second, "shared/" + file, "indigo-version-two", ct);
        await SyncthingObservation.Matches(runtime, deployment.First, "incoming/" + file, "indigo-version-two", ct);
    }
}
