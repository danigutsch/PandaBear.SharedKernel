using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Checks device trust, listener ownership, path and per-folder membership for file synchronization.</summary>
public sealed class SyncthingDeclarationTests
{
    private const string Local = "QQPFZ6K-A2RTEOQ-3HDJW6M-SOUK6RP-X47K6WR-I5RUIWX-ZCVK4F3-BGJAVAU";
    private const string Remote = "GN5TZTZ-JV5TZXE-3HS3VCM-PHFIZD4-NZHFOAH-E5F53IP-VSNPZMA-WTQCFA5";
    private static SyncthingService Node => new("sync", "example-1", "/srv/syncthing", new(Local,
        new("sync-cert", "account.sops.yaml#certificate"), new("sync-key", "account.sops.yaml#key")), "example-net", 22000,
        [new(Remote, "tcp://[2001:db8::2]:22000")], [new("shared", "documents", [Remote])]);

    [Fact]
    public void Accepts_an_ipv6_peer_with_an_explicit_trust_relationship()
    {
        // Act, Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(Node)).Status.ShouldBe(ResultStatus.Ok);
    }

    [Fact]
    public void Exposes_the_certificate_and_private_key_as_independent_credential_bindings()
    {
        // Act
        var node = Node;

        // Assert
        node.Credentials.ShouldBe([node.Identity.Certificate, node.Identity.PrivateKey]);
    }

    [Theory]
    [InlineData("invalid-size", "deviceId")]
    [InlineData("invalid-letter", "deviceId")]
    [InlineData("invalid-padding", "deviceId")]
    [InlineData("duplicate-identity", "deviceId")]
    [InlineData("self-trust", "peers")]
    [InlineData("duplicate-peer", "peers")]
    [InlineData("empty-peers", "peers")]
    [InlineData("unknown-port", "peers")]
    [InlineData("empty-folders", "folders")]
    [InlineData("invalid-mode", "folders")]
    [InlineData("empty-sharing", "folders")]
    [InlineData("undeclared-device", "folders")]
    [InlineData("repeated-device", "folders")]
    [InlineData("shared-directory", "folders")]
    [InlineData("folder-traversal", "folders")]
    [InlineData("duplicate-binding", "identity")]
    public void Refuses_ambiguous_routes_identity_and_folder_permissions(string defect, string field)
    {
        // Arrange
        var node = Node;
        var folder = node.Folders[0];
        var invalid = defect switch
        {
            "invalid-size" => node with { Identity = node.Identity with { DeviceId = "short" } },
            "invalid-letter" => node with { Identity = node.Identity with { DeviceId = "1" + Local[1..] } },
            "invalid-padding" => node with { Identity = node.Identity with { DeviceId = Local[..^2] + "BB" } },
            "self-trust" => node with { Peers = [node.Peers[0] with { DeviceId = Local }] },
            "duplicate-peer" => node with { Peers = [node.Peers[0], node.Peers[0]] },
            "empty-peers" => node with { Peers = [] },
            "unknown-port" => node with { Peers = [node.Peers[0] with { Address = "tcp://example.test" }] },
            "empty-folders" => node with { Folders = [] },
            "invalid-mode" => node with { Folders = [folder with { Mode = (SyncthingFolderMode)100 }] },
            "empty-sharing" => node with { Folders = [folder with { Devices = [] }] },
            "undeclared-device" => node with { Folders = [folder with { Devices = [Local] }] },
            "repeated-device" => node with { Folders = [folder with { Devices = [Remote, Remote] }] },
            "shared-directory" => node with { Folders = [folder, folder with { Id = "other", Directory = "Documents" }] },
            "folder-traversal" => node with { Folders = [folder with { Directory = ".." }] },
            "duplicate-binding" => node with { Identity = node.Identity with { PrivateKey = node.Identity.Certificate } },
            _ => node
        };
        var site = defect == "duplicate-identity" ? InventoryFixture.WithServices(invalid, node with { Id = "second" }) : InventoryFixture.WithServices(invalid);

        // Act
        var expectedField = (defect == "duplicate-identity" ? "services[1]." : "services[0].") + field;

        // Assert
        InventoryValidator.Validate(site).ValidationErrors().Keys.ShouldContain(expectedField);
    }
}
