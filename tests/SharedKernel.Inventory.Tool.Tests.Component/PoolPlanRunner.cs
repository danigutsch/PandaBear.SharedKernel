using System.CommandLine;
using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>storage pools plan</c> on synthetic documents.</summary>
internal static class PoolPlanRunner
{
    /// <summary>Runs the command on an input file and checks that the output never names the file.</summary>
    internal static async Task<(int ExitCode, string Output, string Error)> Run(JsonObject site)
    {
        ArgumentNullException.ThrowIfNull(site);
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "private-plan.json");
        await File.WriteAllTextAsync(path, site.ToJsonString(), TestContext.Current.CancellationToken);
        var result = await Invoke("storage", "pools", "plan", "--input", path);
        (result.Output + result.Error).ShouldNotContain("private-plan", StringComparison.Ordinal);
        return result;
    }

    /// <summary>Runs the operator on text supplied through standard input.</summary>
    internal static async Task<(int ExitCode, string Output, string Error)> RunStandardInput(string text)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await PoolPlanOperator.Run(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null },
            "-",
            TestContext.Current.CancellationToken,
            () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)));
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Runs the command on a file with exactly the supplied text.</summary>
    internal static async Task<(int ExitCode, string Output, string Error)> RunText(string text)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "plan.json");
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        return await Invoke("storage", "pools", "plan", "--input", path);
    }
}
