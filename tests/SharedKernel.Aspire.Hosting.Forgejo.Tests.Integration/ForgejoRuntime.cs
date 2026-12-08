using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests;

/// <summary>Runs backup and lifecycle commands against the containers and volumes owned by one test.</summary>
internal sealed class ForgejoRuntime : IAsyncDisposable
{
    private readonly string _executable = new PathExecutableResolver(Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows()).Resolve(Environment.GetEnvironmentVariable("ASPIRE_CONTAINER_RUNTIME") ?? "docker");
    private readonly SystemProcessRunner _runner = new();

    private readonly List<string> _volumes = [];

    /// <summary>Creates unique volumes and records successful allocations for cleanup.</summary>
    internal async Task CreateVolumes(CancellationToken ct, params string[] names)
    {
        foreach (var volume in names)
        {
            await Run(ct, "volume", "create", volume);
            _volumes.Add(volume);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        using var cleanup = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        if (_volumes.Count > 0)
        {
            await Run(cleanup.Token, ["volume", "rm", .. _volumes]);
        }
    }

    /// <summary>Runs a runtime command and keeps diagnostics and credentials out of the test output.</summary>
    internal async Task<string> Run(CancellationToken ct, params string[] arguments)
    {
        var start = new ProcessStartInfo(_executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var result = await _runner.Run(start, null, ct);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Container operation {arguments[0]} failed with exit code {result.ExitCode}.");
        }

        return result.StandardOutput;
    }
}
