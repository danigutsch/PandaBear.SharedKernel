using System.Diagnostics;

namespace SharedKernel.Repository.Tests;

/// <summary>Starts dotnet and the built metrics executable for CLI regression tests.</summary>
internal static class CodeMetricsProcess
{
    /// <summary>Runs a code-metrics command in the consumer directory.</summary>
    internal static async Task<RepositoryToolResult> RunTool(string directory, params string[] args) =>
        await Run(directory, [Path.Combine(AppContext.BaseDirectory, "SharedKernel.CodeMetrics.Tool.dll"), .. args]);

    /// <summary>Runs the SDK host and captures its exit status and output.</summary>
    internal static async Task<RepositoryToolResult> Run(string directory, params string[] args)
    {
        var info = new ProcessStartInfo(DotnetHost.Path) { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in args)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = new RunningCiTool(Process.Start(info)!);
        return await process.Exited(TestContext.Current.CancellationToken);
    }
}
