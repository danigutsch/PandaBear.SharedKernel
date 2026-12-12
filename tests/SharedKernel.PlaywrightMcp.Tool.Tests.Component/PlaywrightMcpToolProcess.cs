using System.Diagnostics;
using System.Globalization;

namespace SharedKernel.PlaywrightMcp.Tool.Tests.Component;

/// <summary>The built Playwright MCP tool running as a separate process, with its output captured.</summary>
internal sealed class PlaywrightMcpToolProcess : IAsyncDisposable
{
    private static readonly string[] IsolatedVariables =
    [
        "PLAYWRIGHT_MCP_ENGINE",
        "PLAYWRIGHT_MCP_NETWORK_ACCESS",
        "PLAYWRIGHT_MCP_IMAGE_RESPONSES",
        "DOCKER_HOST",
        "DOCKER_CONTEXT",
        "CONTAINER_HOST",
        "CONTAINER_CONNECTION"
    ];

    private readonly Process _process;
    private readonly FakeDockerEngine _engine;
    private readonly Task<string> _standardOutput;
    private readonly Task<string> _standardError;

    private PlaywrightMcpToolProcess(Process process, FakeDockerEngine engine)
    {
        _process = process;
        _engine = engine;
        _standardOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        _standardError = process.StandardError.ReadToEndAsync(CancellationToken.None);
    }

    /// <summary>Starts the tool with <c>serve</c>, the fake engine as its <c>PATH</c>, and the engine and host variables removed.</summary>
    public static PlaywrightMcpToolProcess StartServer(FakeDockerEngine engine)
    {
        var fileName = OperatingSystem.IsWindows()
            ? "SharedKernel.PlaywrightMcp.Tool.exe"
            : "SharedKernel.PlaywrightMcp.Tool";
        var startInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, fileName))
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add("serve");
        startInfo.Environment["PATH"] = engine.DirectoryPath;
        foreach (var variable in IsolatedVariables)
        {
            startInfo.Environment.Remove(variable);
        }

        var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            process.Dispose();
            throw new InvalidOperationException("The Playwright MCP tool did not start.");
        }

        return new PlaywrightMcpToolProcess(process, engine);
    }

    /// <summary>Sends SIGTERM to the tool process and fails if the signal could not be sent.</summary>
    public async Task SendTerminationSignal(CancellationToken ct)
    {
        var startInfo = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add("kill -TERM \"$1\"");
        startInfo.ArgumentList.Add("sh");
        startInfo.ArgumentList.Add(_process.Id.ToString(CultureInfo.InvariantCulture));
        using var signal = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The termination signal could not be sent.");
        await signal.WaitForExitAsync(ct);
        if (signal.ExitCode != 0)
        {
            throw new InvalidOperationException($"Sending SIGTERM failed with exit code {signal.ExitCode}.");
        }
    }

    /// <summary>Kills the tool process alone, so that it cannot stop the runtime it started.</summary>
    public void KillWithoutDescendants()
    {
        _process.Kill();
    }

    /// <summary>
    /// Waits for the tool to exit and returns its exit code and captured output. A runtime that outlived the tool is
    /// stopped first, because it holds the captured streams open; <paramref name="ct"/> bounds the whole wait.
    /// </summary>
    public async Task<ProcessOutput> WaitForExit(CancellationToken ct)
    {
        await _process.WaitForExitAsync(ct);
        _engine.StopRuntime();
        var output = await Task.WhenAll(_standardOutput, _standardError).WaitAsync(ct);
        return new ProcessOutput(_process.ExitCode, output[0], output[1]);
    }

    /// <summary>Kills the process tree if still running and releases the process.</summary>
    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync(CancellationToken.None);
        }

        _process.Dispose();
    }
}
