using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds snapshot plan inputs and runs <c>storage snapshots</c> on them.</summary>
internal static class SnapshotInputs
{
    /// <summary>Returns a live task that matches desired task of the snapshot tests.</summary>
    internal static string Live()
        => JsonNode.Parse("""{"id": 7, "dataset": "pool/data", "naming_schema": "auto-%Y%m%d", "recursive": false, "lifetime_value": 14, "lifetime_unit": "DAY", "enabled": true, "schedule": {"minute": "0", "hour": "3", "dom": "*", "month": "*", "dow": "*"}}""")!.ToJsonString();

    /// <summary>Runs <c>storage snapshots &lt;verb&gt;</c> on an input file.</summary>
    internal static async Task<(int ExitCode, string Output, string Error)> Run(string verb, string payload)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "private-plan.json");
        await File.WriteAllTextAsync(path, payload, TestContext.Current.CancellationToken);
        var result = await Invoke("storage", "snapshots", verb, "--input", path);
        (result.Output + result.Error).ShouldNotContain("private-plan", StringComparison.Ordinal);
        return result;
    }

    /// <summary>Returns an input from the JSON of the desired and the live tasks.</summary>
    internal static string Payload(string desired, string live) => $$"""{"desired": [{{desired}}], "live": [{{live}}]}""";
}
