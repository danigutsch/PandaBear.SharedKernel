using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Checks retention against conflicting devices, host resources and credentials through the inventory validator.</summary>
public sealed class RetainedSyncthingDeclarationTests
{
    private const string Local = "QQPFZ6K-A2RTEOQ-3HDJW6M-SOUK6RP-X47K6WR-I5RUIWX-ZCVK4F3-BGJAVAU";
    private const string Remote = "GN5TZTZ-JV5TZXE-3HS3VCM-PHFIZD4-NZHFOAH-E5F53IP-VSNPZMA-WTQCFA5";

    private static RetainedSyncthingService Placement => new("keeper", "example-1", "/srv/native", "/srv/content", "/shared", Local,
        "private/review.xml", new string('a', 64), new("example-net", 8384), "operator", "example-net", 22000,
        [new SyncthingFolder("incoming", "archive", [Remote]) { Mode = SyncthingFolderMode.ReceiveOnly }]);

    [Theory]
    [InlineData("original", null)]
    [InlineData("self-trust", "folders")]
    [InlineData("unknown-peer", "folders")]
    [InlineData("bad-digest", "reviewedConfig")]
    [InlineData("short-digest", "reviewedConfig")]
    [InlineData("empty-user", "guiUser")]
    [InlineData("invalid-identity", "reviewedConfig")]
    [InlineData("traversal", "reviewedConfig")]
    [InlineData("control-user", "guiUser")]
    [InlineData("long-user", "guiUser")]
    [InlineData("relative-content", "contentRoot")]
    [InlineData("relative-target", "contentRoot")]
    [InlineData("overlapping", "contentRoot")]
    [InlineData("system-target", "contentRoot")]
    public void Requires_distinct_controls_and_an_original_identity(string defect, string? field)
    {
        // Arrange
        var original = Placement;
        var folder = original.Folders[0];
        var service = defect switch
        {
            "self-trust" => original with { Folders = [folder with { Devices = [Local] }] },
            "unknown-peer" => original with { Folders = [folder with { Devices = ["unknown"] }] },
            "bad-digest" => original with { ConfigSha256 = new string('x', 64) },
            "short-digest" => original with { ConfigSha256 = "012" },
            "empty-user" => original with { GuiUser = string.Empty },
            "invalid-identity" => original with { DeviceId = "unknown" },
            "traversal" => original with { ConfigPath = "../review.xml" },
            "control-user" => original with { GuiUser = "bad\nuser" },
            "long-user" => original with { GuiUser = new string('x', 129) },
            "relative-content" => original with { ContentRoot = "content" },
            "relative-target" => original with { ContentTarget = "shared" },
            "overlapping" => original with { ContentRoot = original.StorageRoot },
            "system-target" => original with { ContentTarget = "/etc/shared" },
            _ => original
        };

        // Act
        var result = InventoryValidator.Validate(InventoryFixture.WithServices(service));

        // Assert
        if (field is null)
        {
            result.Status.ShouldBe(ResultStatus.Ok);
        }
        else
        {
            result.ValidationErrors().Keys.ShouldContain("services[0]." + field);
        }
    }

    [Theory]
    [InlineData("bin")]
    [InlineData("boot")]
    [InlineData("dev")]
    [InlineData("etc")]
    [InlineData("home")]
    [InlineData("lib")]
    [InlineData("lib64")]
    [InlineData("opt")]
    [InlineData("proc")]
    [InlineData("root")]
    [InlineData("run")]
    [InlineData("sbin")]
    [InlineData("sys")]
    [InlineData("tmp")]
    [InlineData("usr")]
    [InlineData("var")]
    public void Refuses_content_mounts_that_shadow_system_directories(string directory)
    {
        // Act
        var site = InventoryFixture.WithServices(Placement with { ContentTarget = "/" + directory + "/existing" });

        // Assert
        InventoryValidator.Validate(site).ValidationErrors().Keys.ShouldContain("services[0].contentRoot");
    }

    [Fact]
    public void Refuses_overlapping_content_owned_by_another_retained_writer()
    {
        // Arrange
        var first = Placement;
        var second = first with
        {
            Id = "second",
            StorageRoot = "/srv/other-native",
            ContentRoot = first.ContentRoot + "/child",
            Gui = first.Gui with { Port = 8484 },
            SyncPort = 23000,
            DeviceId = Remote,
            Folders = [first.Folders[0] with { Devices = [Local] }]
        };

        // Act
        var errors = InventoryValidator.Validate(InventoryFixture.WithServices(first, second)).ValidationErrors();

        // Assert
        errors.Keys.ShouldContain("services[0].contentRoot");
        errors.Keys.ShouldContain("services[1].contentRoot");
    }

    [Theory]
    [InlineData(SyncthingFolderMode.ReceiveOnly, "receiveonly")]
    [InlineData(SyncthingFolderMode.SendOnly, "sendonly")]
    [InlineData(SyncthingFolderMode.SendReceive, "sendreceive")]
    public void Exposes_the_original_native_folder_direction(SyncthingFolderMode mode, string expected)
    {
        // Act, Assert
        (new SyncthingFolder("f", "d", [Remote]) { Mode = mode }).NativeMode.ShouldBe(expected);
    }

    [Fact]
    public void Rejects_unknown_native_directions()
    {
        // Act
        var folder = new SyncthingFolder("f", "d", [Remote]) { Mode = (SyncthingFolderMode)100 };
        Action read = () => _ = folder.NativeMode;

        // Assert
        read.ShouldThrow<InvalidOperationException>();
    }
}
