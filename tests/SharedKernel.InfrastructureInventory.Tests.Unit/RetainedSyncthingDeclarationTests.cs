using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Tests;

/// <summary>Checks retention against conflicting devices, host resources and credentials through the inventory validator.</summary>
public sealed class RetainedSyncthingDeclarationTests
{
    private const string Local = "QQPFZ6K-A2RTEOQ-3HDJW6M-SOUK6RP-X47K6WR-I5RUIWX-ZCVK4F3-BGJAVAU";
    private const string Remote = "GN5TZTZ-JV5TZXE-3HS3VCM-PHFIZD4-NZHFOAH-E5F53IP-VSNPZMA-WTQCFA5";

    [Theory]
    [InlineData("original", null)]
    [InlineData("self-trust", "folders")]
    [InlineData("unknown-peer", "folders")]
    [InlineData("bad-digest", "reviewedConfig")]
    [InlineData("short-digest", "reviewedConfig")]
    [InlineData("empty-user", "guiUser")]
    [InlineData("overlapping", "contentRoot")]
    [InlineData("system-target", "contentRoot")]
    public void Requires_distinct_controls_and_an_original_identity(string defect, string? field)
    {
        var folder = new SyncthingFolder("incoming", "archive", [Remote]) { Mode = SyncthingFolderMode.ReceiveOnly };
        var original = new RetainedSyncthingService("keeper", "example-1", "/srv/native", "/srv/content", "/shared", Local,
            "private/review.xml", new string('a', 64), new("example-net", 8384), "operator", "example-net", 22000, [folder]);
        var service = defect switch
        {
            "self-trust" => original with { Folders = [folder with { Devices = [Local] }] },
            "unknown-peer" => original with { Folders = [folder with { Devices = ["unknown"] }] },
            "bad-digest" => original with { ConfigSha256 = new string('x', 64) },
            "short-digest" => original with { ConfigSha256 = "012" },
            "empty-user" => original with { GuiUser = string.Empty },
            "overlapping" => original with { ContentRoot = original.StorageRoot },
            "system-target" => original with { ContentTarget = "/etc/shared" },
            _ => original
        };

        var result = InventoryValidator.Validate(InventoryFixture.WithServices(service));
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
    [InlineData(SyncthingFolderMode.ReceiveOnly, "receiveonly")]
    [InlineData(SyncthingFolderMode.SendOnly, "sendonly")]
    [InlineData(SyncthingFolderMode.SendReceive, "sendreceive")]
    public void Exposes_the_original_native_folder_direction(SyncthingFolderMode mode, string expected) =>
        (new SyncthingFolder("f", "d", [Remote]) { Mode = mode }).NativeMode.ShouldBe(expected);

    [Fact]
    public void Rejects_unknown_native_directions()
    {
        var folder = new SyncthingFolder("f", "d", [Remote]) { Mode = (SyncthingFolderMode)100 };
        Action read = () => _ = folder.NativeMode;

        read.ShouldThrow<InvalidOperationException>();
    }
}
