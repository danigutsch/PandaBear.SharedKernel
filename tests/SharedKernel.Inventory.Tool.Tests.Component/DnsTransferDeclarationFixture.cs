namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the normal site declaration command with isolated source and output streams.</summary>
internal static class DnsTransferDeclarationFixture
{
    /// <summary>Writes synthetic YAML and invokes the descriptor command.</summary>
    public static async Task<(int Exit, string Output)> Describe(string source)
    {
        using var root = new TemporaryDirectory();
        var file = Path.Join(root.Path, "pair.yaml");
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(file, source, ct);
        var run = await InventoryCommandHarness.Capture(InventoryCommandLine.Create().Parse(["dns-transfer", "describe", "--site", file]), ct);
        return (run.ExitCode, run.Output);
    }
}
