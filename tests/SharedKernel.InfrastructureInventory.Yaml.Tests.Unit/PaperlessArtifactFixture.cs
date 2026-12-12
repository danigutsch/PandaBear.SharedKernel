using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Loads the portable document site and public native roles used in exact field mutation checks.</summary>
internal static class PaperlessArtifactFixture
{
    /// <summary>Loads the public sample declaration and its captured native Compose fields.</summary>
    internal static async Task<(Inventory Site, JsonObject Native)> Load(CancellationToken ct)
    {
        var read = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), ct);
        var native = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Fixtures", "paperless-compose.json"), ct);
        return (read.ShouldBeSuccess(), JsonNode.Parse(native)!.AsObject());
    }
}
