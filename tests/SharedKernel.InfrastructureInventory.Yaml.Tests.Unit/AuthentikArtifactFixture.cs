using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Loads the synthetic standby artifact captured from Aspire and applies one explicit field mutation.</summary>
internal static class AuthentikArtifactFixture
{
    /// <summary>The independently declared fixture database system ID.</summary>
    internal const string SystemIdentifier = "5917538123951982639";

    /// <summary>Reads the same site declaration and native resource fields used by the real publisher.</summary>
    internal static async Task<(Inventory Site, JsonObject Native)> Load(CancellationToken ct)
    {
        var site = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml"), ct);
        var parsed = InventoryYamlReader.Read(site + "  standby: {systemIdentifier: '" + SystemIdentifier + "'}\n");
        var native = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Fixtures", "authentik-standby-compose.json"), ct);
        return (parsed.ShouldBeSuccess(), JsonNode.Parse(native)!.AsObject());
    }
}
