using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Provides synthetic middleware responses and invokes the operator with a private snapshot.</summary>
internal static class PoolDiscoveryFixture
{
    /// <summary>A two-disk declaration and separately ordered native pool topology.</summary>
    internal const string Snapshot = """
        {
          "version": 1,
          "desired": [{"name": "archive", "topology": {"data": [{"type":"MIRROR","disk_identifiers":[{"expected_serial":"left"},{"expected_serial":"right"}]}]}}],
          "bootDisks": ["vdc"],
          "disks": [{"identifier":"bay-a","serial":"left","devname":"vda","model":"small","subsystem":"scsi","pool":null},
                    {"identifier":"bay-b","serial":"right","devname":"vdb","model":"large","subsystem":"scsi","pool":null}],
          "active": [{"name":"archive","guid":18446744073709551614,"topology":{"data":[{"type":"MIRROR","children":[{"disk":"vdb"},{"device":"vda"}]}]}}],
          "importable": []
        }
        """;

    /// <summary>Replaces a selected observation in the synthetic snapshot.</summary>
    internal static void Set(JsonObject site, string field, string json)
    {
        ArgumentNullException.ThrowIfNull(field);
        var segments = field.Split('/');
        JsonNode node = site;
        foreach (var segment in segments[..^1])
        {
            node = node is JsonArray array ? array[int.Parse(segment, System.Globalization.CultureInfo.InvariantCulture)]! : node[segment]!;
        }

        if (node is JsonArray items)
        {
            items[int.Parse(segments[^1], System.Globalization.CultureInfo.InvariantCulture)] = JsonNode.Parse(json);
        }
        else
        {
            node[segments[^1]] = JsonNode.Parse(json);
        }
    }

    /// <summary>Executes pool resolution with a new input file for each observation.</summary>
    internal static async Task<(int ExitCode, string Output, string Error)> Resolve(JsonObject site)
    {
        using var root = new TemporaryDirectory();
        var input = Path.Join(root.Path, "inventory.json");
        await File.WriteAllTextAsync(input, site.ToJsonString(), TestContext.Current.CancellationToken);
        return await Invoke("storage", "resolve-pools", "--input", input);
    }
}
