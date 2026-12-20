using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Checks that publishing and applying a review cannot change repository isolation or credential custody.</summary>
public sealed class RestServerArtifactTests
{
    [Theory]
    [InlineData("approved", true)]
    [InlineData("arbitrary-command", false)]
    [InlineData("cross-account-verifier", false)]
    [InlineData("unprotected-health", false)]
    [InlineData("other-mount", false)]
    [InlineData("health-disabled", false)]
    [InlineData("other-internal-port", false)]
    [InlineData("other-listener", false)]
    [InlineData("additional-capability", false)]
    [InlineData("internal", true)]
    [InlineData("unexpected-published-port", false)]
    [InlineData("ipv6", true)]
    [InlineData("other-host", false)]
    [InlineData("image", false)]
    [InlineData("restart", false)]
    [InlineData("grace", false)]
    [InlineData("entrypoint", false)]
    [InlineData("network", false)]
    [InlineData("extra-env", false)]
    [InlineData("malformed", false)]
    public async Task Only_accepts_the_declared_append_only_backup_service(string change, bool valid)
    {
        // Act
        var parsed = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "rest-server.yaml"), TestContext.Current.CancellationToken);

        // Assert
        var site = parsed.ShouldBeSuccess();
        var server = (RestServerService)site.Services.ShouldHaveSingleItem();
        var native = new JsonObject
        {
            ["expose"] = new JsonArray("8000"),
            ["image"] = RestServerComposeProfile.Image,
            ["entrypoint"] = new JsonArray("/bin/sh"),
            ["command"] = new JsonArray(RestServerComposeProfile.Arguments(server, compose: true).Select(s => (JsonNode?)s).ToArray()),
            ["restart"] = "unless-stopped",
            ["stop_grace_period"] = "10s",
            ["networks"] = new JsonArray("aspire"),
            ["ports"] = new JsonArray("192.0.2.67:8342:8000"),
            ["environment"] = new JsonObject { ["SITE_REST_HASH_0"] = "${ARCHIVIST_VERIFIER}", ["SITE_REST_HASH_1"] = "${LAPTOP_VERIFIER}" },
            ["healthcheck"] = new JsonObject { ["test"] = new JsonArray("CMD-SHELL", RestServerComposeProfile.Challenge), ["interval"] = "15s", ["timeout"] = "5s", ["retries"] = "4", ["start_period"] = "0s" },
            ["volumes"] = new JsonArray(new JsonObject { ["type"] = "bind", ["source"] = server.StorageRoot, ["target"] = "/data", ["read_only"] = "false" })
        };
        var host = site.Hosts[0];
        switch (change)
        {
            case "internal":
                server = server with { Http = null };
                native.Remove("ports");
                break;
            case "unexpected-published-port":
                server = server with { Http = null };
                break;
            case "ipv6":
                host = host with { Addresses = [new InventoryAddress(server.Http!.Network, "2001:db8::40")] };
                native["ports"] = new JsonArray("[2001:db8::40]:8342:8000");
                break;
            case "other-host":
                host = host with { Id = "other" };
                break;
            case "image":
                native["image"] = "restic/rest-server:latest";
                break;
            case "restart":
                native["restart"] = "never";
                break;
            case "grace":
                native["stop_grace_period"] = "1s";
                break;
            case "entrypoint":
                native["entrypoint"] = "/bin/sh";
                break;
            case "network":
                native["networks"] = new JsonArray("other");
                break;
            case "extra-env":
                native["environment"]!["EXTRA"] = "x";
                break;
            case "malformed":
                native["image"] = new JsonObject();
                break;
            case "arbitrary-command":
                native["command"]![2] = "rest-server --no-auth";
                break;
            case "cross-account-verifier":
                native["environment"]!["SITE_REST_HASH_0"] = "${LAPTOP_VERIFIER}";
                break;
            case "unprotected-health":
                native["healthcheck"]!["test"]![1] = "true";
                break;
            case "health-disabled":
                native["healthcheck"]!["disable"] = "true";
                break;
            case "other-internal-port":
                native["expose"]![0] = "9999";
                break;
            case "other-mount":
                native["volumes"]![0]!["source"] = "/srv/other-site";
                break;
            case "other-listener":
                native["ports"]![0] = "0.0.0.0:8342:8000";
                break;
            case "additional-capability":
                native["privileged"] = "true";
                break;
        }

        RestServerComposeInspector.Matches(server, host, native).ShouldBe(valid);
    }
}
