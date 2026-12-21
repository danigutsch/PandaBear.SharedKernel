using System.Text;
using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the disk claim, credential frame and runtime contract of a declared Syncthing peer.</summary>
public sealed class GuestSyncthingTests
{
    private const string Device = "SSV7NJ7-IYAN5K5-H4N4YPA-G6ZDXLK-EVCXV5A-KO7JZV6-DC3BFMQ-KQOH3AR";
    private const string Peer = "2C6GTTU-OERDITB-PWNX5Y6-7MWXYKS-MZW35FC-6IQL5JW-6Y4AK35-QNH2GAV";

    private static InventoryHost Host { get; } = ServiceArtifactFixture.Site().Hosts[0];

    [Fact]
    public async Task Declared_peer_has_its_own_storage_claim_and_both_independent_identity_references()
    {
        // Act
        var service = Service;

        // Assert
        ServiceGuest.Layout([service]).ShouldBe([service.Id, "syncthing", service.StorageRoot, "-"]);
        var selected = new List<string>();
        var opened = await ServicePasswords.Read([service], (reference, _) =>
        {
            selected.Add(reference.ToString());
            return Task.FromResult(Result.Ok(SecretBytes.CopyOf("Zml4dHVyZQ=="u8)));
        }, TestContext.Current.CancellationToken);
        using var secrets = opened.ShouldBeSuccess();

        selected.ShouldBe([service.Identity.Certificate.Secret, service.Identity.PrivateKey.Secret]);
        Encoding.UTF8.GetString(secrets.Frame([])).ShouldBe("SYNC_CERT=\"Zml4dHVyZQ==\"\nSYNC_KEY=\"Zml4dHVyZQ==\"\n");
    }

    [Theory]
    [InlineData("1000:1000", false, false, "restore Syncthing control settings for sync")]
    [InlineData("0:0", false, false, "reconcile service sync")]
    [InlineData("1000:1000", true, false, "reconcile service sync")]
    [InlineData("1000:1000", false, true, "reconcile service sync")]
    public async Task Effective_control_mismatch_or_runtime_privilege_and_mount_drift_can_repair_only_the_selected_peer(string user, bool exposedGui, bool wrongStorage, string expected)
    {
        // Arrange
        var host = Host;
        var service = Service;
        var sockets = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["22000/tcp"] = new[] { new { HostIp = host.Addresses[0].Value, HostPort = "22081" } },
        };
        if (exposedGui)
        {
            sockets.Add("8384/tcp", new[] { new { HostIp = "0.0.0.0", HostPort = "8384" } });
        }

        var source = wrongStorage ? "/srv/other" : service.StorageRoot;
        var bind = new[] { new { Type = "bind", RW = true, Destination = "/var/syncthing", Source = source } };
        var runtime = JsonSerializer.Serialize(bind) + "\n" + JsonSerializer.Serialize(sockets) + "\n" +
            JsonSerializer.Serialize(new Dictionary<string, object>(StringComparer.Ordinal) { [host.Management!.Project + "_aspire"] = new { } });
        var observer = ScriptedProcessRunner.Answering(run => new ProcessOutput(0, run.Arguments switch
        {
            _ when run.Arguments.Contains("observe") => "reviewed\ncredentials",
            ["ps", ..] => "0123456789ab|sync",
            ["image", ..] => "image-sha",
            ["inspect", "--format", "{{.Config.User}}", ..] => user,
            ["inspect", "--format", var properties, ..] when properties.Contains(".State.Status", StringComparison.Ordinal) => "sync-image|image-sha|running|healthy|unless-stopped",
            ["inspect", ..] => runtime,
            _ => """{"myID":"unexpected-native-peer"}""",
        }));
        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), [], "reviewed",
            new Dictionary<string, string>(StringComparer.Ordinal) { [service.Id] = "sync-image" }, "credentials");

        // Act
        var observed = await ServiceObservation.Read(host, observer, inputs, [service], TestContext.Current.CancellationToken);

        // Assert
        var state = observed.ShouldBeSuccess();
        state.Changes.ShouldBe([expected]);
        state.Recreate.ShouldBe([service.Id]);
    }

    private static SyncthingService Service => new("sync", Host.Id, "/srv/sync",
        new(Device, new("sync-cert", "sync.sops.yaml#certificate"), new("sync-key", "sync.sops.yaml#key")), Host.Addresses[0].NetworkId, 22081,
        [new(Peer, "tcp://192.0.2.22:22000")], [new("exchange", "shared", [Peer])]);
}
