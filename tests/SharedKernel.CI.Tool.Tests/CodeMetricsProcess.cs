using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Starts dotnet and the built metrics executable for CLI regression tests.</summary>
internal static class CodeMetricsProcess
{
    /// <summary>Runs a code-metrics command in the consumer directory.</summary>
    public static async Task<CommandRun> RunTool(string directory, params string[] args) =>
        await Run(directory, [Path.Combine(AppContext.BaseDirectory, "SharedKernel.CodeMetrics.Tool.dll"), .. args]);

    /// <summary>Runs the SDK host and captures its exit status and output.</summary>
    public static async Task<CommandRun> Run(string directory, params string[] args)
    {
        using var process = new RunningCiTool(Process.Start(DotnetStartInfo.Create(directory, args))!);
        return await process.Exited(TestContext.Current.CancellationToken);
    }
}
