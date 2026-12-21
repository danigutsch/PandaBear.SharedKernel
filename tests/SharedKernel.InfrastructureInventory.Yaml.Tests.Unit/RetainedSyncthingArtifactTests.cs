using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Checks an installed publisher's native retained-writer shape against changes to safety or custody.</summary>
public sealed class RetainedSyncthingArtifactTests
{
    [Theory]
    [InlineData("", null)]
    [InlineData("profiles", null)]
    [InlineData("command/5", "\"different-review\"")]
    [InlineData("ports/2", "\"192.0.2.41:22141:22000/tcp\"")]
    [InlineData("ports/0", "\"0.0.0.0:18884:8384/tcp\"")]
    [InlineData("user", "\"0:0\"")]
    [InlineData("volumes/1/source", "\"/srv/different\"")]
    public async Task Requires_the_complete_approved_native_resource(string path, string? replacement)
    {
        // Arrange
        var fixtures = Path.Join(AppContext.BaseDirectory, "Fixtures");
        var ct = TestContext.Current.CancellationToken;

        // Act
        var parsed = await InventoryYamlReader.ReadFile(Path.Join(fixtures, "retained-syncthing.yaml"), ct);

        // Assert
        var site = parsed.ShouldBeSuccess();
        var native = JsonNode.Parse(await File.ReadAllTextAsync(Path.Join(fixtures, "retained-syncthing-compose.json"), ct))!.AsObject();
        if (!string.IsNullOrEmpty(path))
        {
            ComposeArtifactMutation.Change(native["services"]!["amber-sync"]!.AsObject(), path, replacement);
        }

        InventoryComposeInspector.Images(site, "amber", native.ToJsonString()).IsSuccess.ShouldBe(string.IsNullOrEmpty(path));
    }
}
