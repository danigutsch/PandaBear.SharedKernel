using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Inventory.Tool;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests;

/// <summary>Proves native two-way content convergence, rejected pairing, identity and database persistence.</summary>
public sealed class SyncthingConvergenceTests
{
    [Fact]
    public async Task Published_peers_require_matching_pins_and_preserve_both_versions_across_replacement()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = deadline.Token;
        using var scratch = new TemporaryDirectory();
        await using var runtime = new SyncthingRuntime();
        await runtime.Prepare(ct);
        var amber = await SyntheticSyncIdentity.Generate(runtime, ct);
        var indigo = await SyntheticSyncIdentity.Generate(runtime, ct);
        var stranger = await SyntheticSyncIdentity.Generate(runtime, ct);
        amber.DeviceId.ShouldNotBe(indigo.DeviceId);
        var site = await SyncthingTestSite.Site(runtime, amber, indigo, ct);
        var declared = InventoryYamlReader.Read(site).ShouldBeSuccess().Services.Cast<SyncthingService>().ToArray();
        var amberDir = Path.Join(scratch.Path, "amber");
        var indigoDir = Path.Join(scratch.Path, "indigo");
        var amberEnvironment = amber.Parameters("AMBER");
        var indigoEnvironment = indigo.Parameters("INDIGO");

        // The published amber peer initially authorizes a different device for the real indigo address.
        var wrong = site.Replace("deviceId: " + indigo.DeviceId + "\n        address:", "deviceId: " + stranger.DeviceId + "\n        address:", StringComparison.Ordinal)
            .Replace("devices: [" + indigo.DeviceId + "]", "devices: [" + stranger.DeviceId + "]", StringComparison.Ordinal);
        await SyncthingTestSite.Publish(amberDir, wrong, "amber", ct);
        await SyncthingTestSite.Publish(indigoDir, site, "indigo", ct);
        var first = await runtime.Start("amber", amberDir, amberEnvironment, ct);
        var second = await runtime.Start("indigo", indigoDir, indigoEnvironment, ct);
        await SyncthingObservation.Ready(runtime, first, amber.DeviceId, ct);
        await SyncthingObservation.Ready(runtime, second, indigo.DeviceId, ct);
        await SyncthingObservation.Write(runtime, first, "incoming/from-amber", "amber-version-one", ct);
        await SyncthingObservation.Write(runtime, second, "shared/from-indigo", "indigo-version-one", ct);
        await SyncthingObservation.Eventually(async () =>
        {
            var pending = await runtime.Execute(["exec", first, "syncthing", "cli", "--home=/dev/shm/site-syncthing", "show", "pending", "devices"], null, ct);
            return pending.ExitCode == 0 && System.Text.Json.Nodes.JsonNode.Parse(pending.StandardOutput)?[indigo.DeviceId] is not null;
        }, ct);
        var refusedAtAmber = await SyncthingObservation.Digest(runtime, first, "incoming/from-indigo", ct);
        refusedAtAmber.ShouldBeNull();
        var refusedAtIndigo = await SyncthingObservation.Digest(runtime, second, "shared/from-amber", ct);
        refusedAtIndigo.ShouldBeNull();
        var mismatched = await SyncthingReadback.Check(runtime, declared[0], first, ct);
        mismatched.ShouldBeFalse();

        await SyncthingTestSite.Publish(amberDir, site, "amber", ct);
        first = await runtime.Start("amber", amberDir, amberEnvironment, ct);
        await SyncthingObservation.Ready(runtime, first, amber.DeviceId, ct);
        await SyncthingObservation.Matches(runtime, first, "incoming/from-indigo", "indigo-version-one", ct);
        await SyncthingObservation.Matches(runtime, second, "shared/from-amber", "amber-version-one", ct);

        var previousFirst = first;
        var previousSecond = second;
        first = await runtime.Start("amber", amberDir, amberEnvironment, ct);
        second = await runtime.Start("indigo", indigoDir, indigoEnvironment, ct);
        first.ShouldNotBe(previousFirst);
        second.ShouldNotBe(previousSecond);
        await SyncthingObservation.Ready(runtime, first, amber.DeviceId, ct);
        await SyncthingObservation.Ready(runtime, second, indigo.DeviceId, ct);
        await SyncthingObservation.Matches(runtime, first, "incoming/from-indigo", "indigo-version-one", ct);
        await SyncthingObservation.Matches(runtime, second, "shared/from-amber", "amber-version-one", ct);
        var amberVerified = await SyncthingReadback.Check(runtime, declared[0], first, ct);
        var indigoVerified = await SyncthingReadback.Check(runtime, declared[1], second, ct);
        amberVerified.ShouldBeTrue();
        indigoVerified.ShouldBeTrue();
        await SyncthingObservation.Write(runtime, second, "shared/from-amber", "indigo-version-two", ct);
        await SyncthingObservation.Matches(runtime, first, "incoming/from-amber", "indigo-version-two", ct);
    }
}
