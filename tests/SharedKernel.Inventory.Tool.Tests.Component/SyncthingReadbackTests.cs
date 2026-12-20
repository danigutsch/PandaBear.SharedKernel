using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks redacted native command results on a host with an offline synchronization peer.</summary>
public sealed class SyncthingReadbackTests
{
    [Theory]
    [InlineData("match", true)]
    [InlineData("receiveonly", true)]
    [InlineData("wrong-mode", false)]
    [InlineData("failed-command", false)]
    [InlineData("invalid-json", false)]
    [InlineData("wrong-type", false)]
    [InlineData("wrong-id", false)]
    [InlineData("foreign-folder", false)]
    [InlineData("foreign-peer", false)]
    [InlineData("unrestricted-route", false)]
    [InlineData("discovery", false)]
    [InlineData("folder-path", false)]
    [InlineData("folder-membership", false)]
    [InlineData("offline-control", false)]
    public async Task Effective_state_matches_only_the_approved_identity_routes_and_folder_grants(string change, bool expected)
    {
        // Arrange
        var service = new SyncthingService("cloud", "lab", "/srv/files", new("local", new("cert", "ref#cert"), new("key", "ref#key")),
            "lan", 22000, [new("remote", "tcp://peer.test:22000")], [new("records", "mine", ["remote"]) { Mode = change is "receiveonly" or "wrong-mode" ? SyncthingFolderMode.ReceiveOnly : SyncthingFolderMode.SendReceive }]);
        var observer = ScriptedProcessRunner.Answering(run =>
        {
            var args = string.Join(' ', run.Arguments.Skip(5));
            return args switch
            {
                "show system" when change == "failed-command" => new ProcessOutput(1, ""),
                "show system" when change == "invalid-json" => new ProcessOutput(0, "{invalid"),
                "show system" when change == "wrong-type" => new ProcessOutput(0, """{"myID":1}"""),
                "show system" when change == "wrong-id" => new ProcessOutput(0, """{"myID":"other"}"""),
                "show system" => new ProcessOutput(0, """{"myID":"local"}"""),
                "config devices list" => new ProcessOutput(0, change == "foreign-peer" ? "local\nremote\nother" : "remote\nlocal"),
                "config folders list" => new ProcessOutput(0, change == "foreign-folder" ? "records\nfamily" : "records"),
                "config gui raw-address get" => new ProcessOutput(change == "offline-control" ? 1 : 0, "127.0.0.1:8384"),
                "config options raw-listen-addresses list" or "config devices remote addresses list" => new ProcessOutput(0, "0"),
                "config options raw-listen-addresses 0 get" => new ProcessOutput(0, "tcp://0.0.0.0:22000"),
                "config devices remote addresses 0 get" => new ProcessOutput(0, change == "unrestricted-route" ? "dynamic" : "tcp://peer.test:22000"),
                "config folders records type get" => new ProcessOutput(0, change == "receiveonly" ? "receiveonly" : "sendreceive"),
                "config folders records path get" => new ProcessOutput(0, change == "folder-path" ? "/old" : "/var/syncthing/files/mine"),
                "config folders records devices list" => new ProcessOutput(0, change == "folder-membership" ? "local" : "local\nremote"),
                _ => new ProcessOutput(0, change == "discovery" ? "true" : "false")
            };
        });

        // Act
        var result = await SyncthingReadback.Check(observer, service, "test-container", TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(expected);
        string[] prefix = ["exec", "test-container", "syncthing", "cli", "--home=/dev/shm/site-syncthing"];
        observer.Runs.ShouldNotContain(run => run.Forward != null || !run.Arguments.Take(prefix.Length).SequenceEqual(prefix));
    }
}
