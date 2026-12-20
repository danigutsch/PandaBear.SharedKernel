using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Checks native publisher drift that would change peer trust, data mounts or network exposure.</summary>
public sealed class SyncthingArtifactTests
{
    [Theory]
    [InlineData("original", true)]
    [InlineData("ipv6", true)]
    [InlineData("wrong-host", false)]
    [InlineData("ambiguous-address", false)]
    [InlineData("image", false)]
    [InlineData("storage", false)]
    [InlineData("admin-port", false)]
    [InlineData("root", false)]
    [InlineData("configuration", false)]
    [InlineData("secret", false)]
    [InlineData("process", false)]
    [InlineData("capability", false)]
    public async Task Accepts_only_a_complete_unmodified_native_peer(string change, bool valid)
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "syncthing.yaml");

        // Act
        var parsed = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var site = parsed.ShouldBeSuccess();
        var service = (SyncthingService)site.Services[0];
        var host = site.Hosts[0];
        var node = JsonNode.Parse("""
            {
              "image": "docker.io/syncthing/syncthing@sha256:2b71da7c0d0a91a6ae5285ad079226fecc0a365d08b27720e1f7037b018f7546",
              "user":"1000:1000","restart":"unless-stopped","stop_grace_period":"10s","entrypoint":["/bin/sh"],
              "networks":["aspire"],"ports":["192.0.2.41:22141:22000"],"expose":["22000"],
              "environment":{"SITE_CERT":"${AMBER_CERT}","SITE_KEY":"${AMBER_KEY}","STGUIADDRESS":""},
              "volumes":[{"type":"bind","source":"/srv/amber/synchronization","target":"/var/syncthing","read_only":"false"}],
              "healthcheck":{"test":["CMD","curl","-fsS","--max-time","2","http://127.0.0.1:8384/rest/noauth/health"],
                "interval":"10s","timeout":"5s","retries":"5","start_period":"5s"}
            }
            """)!.AsObject();
        node["environment"]!["SITE_CONFIGURATION"] = SyncthingConfiguration.Render(service);
        node["command"] = new JsonArray(SyncthingComposeProfile.Arguments(service.Identity.DeviceId, compose: true).Select(item => (JsonNode?)item).ToArray());
        switch (change)
        {
            case "ipv6":
                host = host with { Addresses = [new InventoryAddress("transport", "2001:db8::8")] };
                node["ports"] = new JsonArray("[2001:db8::8]:22141:22000");
                break;
            case "wrong-host":
                host = host with { Id = "other" };
                break;
            case "ambiguous-address":
                host = host with { Addresses = [] };
                break;
            case "image":
                node["image"] = "docker.io/syncthing/syncthing:latest";
                break;
            case "storage":
                node["volumes"]![0]!["source"] = "/somewhere/else";
                break;
            case "admin-port":
                node["ports"]!.AsArray().Add("0.0.0.0:8384:8384");
                break;
            case "root":
                node["user"] = "0:0";
                break;
            case "configuration":
                node["environment"]!["SITE_CONFIGURATION"] = "<configuration />";
                break;
            case "secret":
                node["environment"]!["SITE_KEY"] = "literal";
                break;
            case "process":
                node["command"] = new JsonArray("serve");
                break;
            case "capability":
                node["privileged"] = "true";
                break;
        }

        SyncthingComposeInspector.Matches(service, host, node).ShouldBe(valid);

        var native = new JsonObject
        {
            ["services"] = new JsonObject { [service.Id] = node },
            ["networks"] = new JsonObject { ["aspire"] = new JsonObject { ["driver"] = "bridge" } },
        };
        var selected = site with { Hosts = [host, .. site.Hosts.Skip(1)] };
        InventoryComposeInspector.Images(selected, host.Id, native.ToJsonString()).IsSuccess.ShouldBe(valid);
    }
}
