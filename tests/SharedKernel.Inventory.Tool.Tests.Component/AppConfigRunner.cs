using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>app-config</c> on documents written to a private directory, and checks that no value or path reaches the transcript.</summary>
internal static class AppConfigRunner
{
    /// <summary>Runs <c>app-config &lt;verb&gt;</c>.</summary>
    /// <param name="verb"><c>plan</c> or <c>verify</c>.</param>
    /// <param name="desired">The desired document.</param>
    /// <param name="current">The live document.</param>
    /// <param name="paths">The paths document, or <see langword="null"/>.</param>
    internal static async Task<(int ExitCode, string Output, string Error)> Run(string verb, string desired, string current, string? paths)
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Join(directory.Path, "desired.json"), desired, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(directory.Path, "current.json"), current, TestContext.Current.CancellationToken);
        var args = new List<string> { "app-config", verb, "--desired", Path.Join(directory.Path, "desired.json"), "--current", Path.Join(directory.Path, "current.json") };
        if (paths is not null)
        {
            await File.WriteAllTextAsync(Path.Join(directory.Path, "paths.json"), paths, TestContext.Current.CancellationToken);
            args.AddRange(["--paths", Path.Join(directory.Path, "paths.json")]);
        }

        var result = await Invoke([.. args]);
        (result.Output + result.Error).ShouldNotContain("fixture-", StringComparison.Ordinal);
        (result.Output + result.Error).ShouldNotContain(directory.Path, StringComparison.Ordinal);
        return result;
    }
}
