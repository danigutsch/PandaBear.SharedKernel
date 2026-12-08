using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Invokes the operator CLI and captures its output.</summary>
internal static class InventoryCommandHarness
{
    /// <summary>Runs a command against the specified arguments.</summary>
    internal static async Task<(int ExitCode, string Output, string Error)> Invoke(params string[] args)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await InventoryCommandLine.Create().Parse(args).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null },
            TestContext.Current.CancellationToken);
        return (exitCode, output.ToString(), error.ToString());
    }
}
