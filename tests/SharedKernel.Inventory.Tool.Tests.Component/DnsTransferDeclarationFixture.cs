using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the normal site declaration command with isolated source and output streams.</summary>
internal static class DnsTransferDeclarationFixture
{
    /// <summary>Writes synthetic YAML and invokes the descriptor command.</summary>
    internal static async Task<(int Exit, string Output)> Describe(string source)
    {
        using var root = new TemporaryDirectory();
        var file = Path.Join(root.Path, "pair.yaml");
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(file, source, ct);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await InventoryCommandLine.Create().Parse(["dns-transfer", "describe", "--site", file])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, ct);
        return (exit, output.ToString());
    }
}
