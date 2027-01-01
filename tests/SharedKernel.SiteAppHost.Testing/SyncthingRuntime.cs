using System.Diagnostics;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Allocates the test-owned engine volumes, private network and peer projects.</summary>
internal sealed class SyncthingRuntime(string network) : IProcessRunner
{
    private readonly string _executable = new PathExecutableResolver(Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows())
        .Resolve(Environment.GetEnvironmentVariable("ASPIRE_CONTAINER_RUNTIME") ?? "docker");
    private readonly SystemProcessRunner _runner = new();
    private readonly List<string> _auxiliary = [];
    private readonly List<string> _volumes = [];
    private readonly List<(string Project, string Directory, bool Retained)> _projects = [];
    private bool _networkCreated;

    /// <summary>Gets the unique fixture network name.</summary>
    public string Network { get; } = network;

    /// <summary>Creates an isolated bridge and makes the pinned image available.</summary>
    public async Task Prepare(CancellationToken ct)
    {
        var inspection = await Execute(["image", "inspect", SyncthingComposeProfile.Image], null, ct);
        if (inspection.ExitCode != 0)
        {
            await Run(["pull", SyncthingComposeProfile.Image], null, ct);
        }

        await Run(["network", "create", "--internal", Network], null, ct);
        _networkCreated = true;
    }

    /// <summary>Creates a persistent volume owned by the native container user.</summary>
    public async Task<string> Storage(string name, CancellationToken ct)
    {
        var volume = Network + "-" + name;
        await Run(["volume", "create", volume], null, ct);
        _volumes.Add(volume);
        await Run(["run", "--rm", "--network=none", "--volume", volume + ":/data", "--entrypoint", "/bin/chown",
            SyncthingComposeProfile.Image, "1000:1000", "/data"], null, ct);
        var volumeOutput = await Run(["volume", "inspect", "--format", "{{.Mountpoint}}", volume], null, ct);
        return volumeOutput.Trim();
    }

    /// <summary>Captures a stopped native process for later independent inspection of its exit code and mounted data.</summary>
    /// <exception cref="InvalidOperationException">The native service accepted a mismatched identity.</exception>
    public async Task<string> Refusal(string[] create, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
    {
        var createOutput = await Run(["create", .. create], environment, ct);
        var container = createOutput.Trim();
        _auxiliary.Add(container);
        await Run(["start", container], null, ct);
        var waitOutput = await Run(["wait", container], null, ct);
        if (waitOutput.Trim() != "65")
        {
            throw new InvalidOperationException("The native service accepted a mismatched identity.");
        }

        return container;
    }

    /// <summary>Starts a test-owned native client and registers it for cleanup even when later readback fails.</summary>
    public async Task StartAuxiliary(string[] arguments, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
    {
        var createOutput = await Run(["create", .. arguments], environment, ct);
        var container = createOutput.Trim();
        _auxiliary.Add(container);
        await Run(["start", container], null, ct);
    }

    /// <summary>Starts or replaces an independently published Compose project on the fixture bridge.</summary>
    public async Task<string> Start(string name, string directory, IReadOnlyDictionary<string, string> secrets, CancellationToken ct, bool retained = false)
    {
        var project = Network + "-" + name;
        if (!_projects.Contains((project, directory, retained)))
        {
            if (!retained)
            {
                var network = $"networks:\n  aspire:\n    external: true\n    name: {Network}\n";
                await File.WriteAllTextAsync(Path.Join(directory, "network.yaml"), network, ct);
            }

            _projects.Add((project, directory, retained));
        }

        return await Replace(name, directory, secrets, ct, retained);
    }

    /// <summary>Replaces a running fixture peer in its originally published project.</summary>
    public async Task<string> Replace(string name, string directory, IReadOnlyDictionary<string, string> secrets, CancellationToken ct, bool retained = false)
    {
        var project = Network + "-" + name;
        var compose = Compose(project, directory, retained);
        await Run([.. compose, "up", "-d", "--force-recreate", "--no-build", "--pull", "never"], secrets, ct);
        var psOutput = await Run([.. compose, "ps", "-q", name + "-sync"], secrets, ct);
        return psOutput.Trim();
    }

    /// <summary>Runs a successful native operation without printing sensitive output.</summary>
    /// <exception cref="InvalidOperationException">The native operation failed.</exception>
    public async Task<string> Run(string[] arguments, IReadOnlyDictionary<string, string>? environment, CancellationToken ct)
    {
        var result = await Execute(arguments, environment, ct);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Native {arguments[0]} operation failed with status {result.ExitCode}.");
        }

        return result.StandardOutput;
    }

    /// <summary>Runs a native observation with its exit code.</summary>
    public async Task<ProcessOutput> Execute(string[] arguments, IReadOnlyDictionary<string, string>? environment, CancellationToken ct)
    {
        var start = new ProcessStartInfo(_executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (var (key, value) in environment)
            {
                start.Environment[key] = value;
            }
        }

        return await _runner.Run(start, null, ct);
    }

    /// <inheritdoc />
    async Task<ProcessOutput> IProcessRunner.Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken) =>
        await Execute([.. startInfo.ArgumentList], null, cancellationToken);

    /// <summary>Removes the resources allocated by this fixture owner.</summary>
    /// <exception cref="InvalidDataException">A container ID of the fixture is invalid.</exception>
    public async ValueTask Stop()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        foreach (var (project, directory, retained) in _projects.AsEnumerable().Reverse())
        {
            var down = await Execute([.. Compose(project, directory, retained), "down", "--volumes"], null, limit.Token);
            if (down.ExitCode != 0)
            {
                var ids = await Run(["ps", "-aq", "--no-trunc", "--filter", "label=com.docker.compose.project=" + project], null, limit.Token);
                foreach (var id in ids.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (id.Length != 64 || !id.All(char.IsAsciiHexDigit))
                    {
                        throw new InvalidDataException("Invalid fixture container ID during scoped cleanup.");
                    }

                    await Run(["rm", "--force", id], null, limit.Token);
                }
            }
        }

        foreach (var container in _auxiliary)
        {
            await Run(["rm", "--force", container], null, limit.Token);
        }

        if (_networkCreated)
        {
            await Run(["network", "rm", Network], null, limit.Token);
        }

        foreach (var volume in _volumes)
        {
            await Run(["volume", "rm", volume], null, limit.Token);
        }
    }

    private static string[] Compose(string project, string directory, bool retained)
    {
        // WHY: Docker publishes host ports on the retained site's own bridge. The other peers connect directly over the shared internal bridge.
        string[] options = retained ? ["--profile", "app"] : ["--file", Path.Join(directory, "network.yaml")];
        return ["compose", "--project-name", project, "--file", Path.Join(directory, "docker-compose.yaml"), .. options];
    }
}
