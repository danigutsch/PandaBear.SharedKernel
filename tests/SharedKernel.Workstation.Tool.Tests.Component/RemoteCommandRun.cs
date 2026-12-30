using System.CommandLine;
using System.Runtime.Versioning;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Runs <c>workstation remote</c> for a machine that a script stands in for.</summary>
[UnsupportedOSPlatform("windows")]
internal static class RemoteCommandRun
{
    /// <summary>Runs <c>plan</c> or <c>apply</c>.</summary>
    public static async Task<CommandRun> Run(this RemoteScenario scenario, string mode)
    {
        using InvariantStringWriter output = new();
        using InvariantStringWriter error = new();
        InvocationConfiguration configuration = new() { Output = output, Error = error, EnableDefaultExceptionHandler = false };
        var command = RemoteCommand.Create(scenario.Root, scenario.Client());
        var exitCode = await command.Parse([mode, "--root", scenario.Root]).InvokeAsync(configuration, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
