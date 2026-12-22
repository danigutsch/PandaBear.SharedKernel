using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>storage pools plan</c> on synthetic documents.</summary>
internal static class PoolPlanRunner
{
    /// <summary>Runs the command on an input file and returns a result that checks that the output never names the file.</summary>
    public static async Task<ScreenedRun> Run(JsonObject site)
    {
        ArgumentNullException.ThrowIfNull(site);
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "private-plan.json");
        await File.WriteAllTextAsync(path, site.ToJsonString(), TestContext.Current.CancellationToken);
        var result = await Invoke("storage", "pools", "plan", "--input", path);
        return new ScreenedRun(result.ExitCode, result.Output, result.Error, new Screening([result.Output + result.Error], ["private-plan"]));
    }

    /// <summary>Runs the operator on text supplied through standard input.</summary>
    public static async Task<CommandRun> RunStandardInput(string text)
    {
        return await Capture(async io => await PoolPlanOperator.Run(
            io,
            "-",
            TestContext.Current.CancellationToken,
            () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text))));
    }

    /// <summary>Runs the command on a file with exactly the supplied text.</summary>
    public static async Task<CommandRun> RunText(string text)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "plan.json");
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        return await Invoke("storage", "pools", "plan", "--input", path);
    }
}
