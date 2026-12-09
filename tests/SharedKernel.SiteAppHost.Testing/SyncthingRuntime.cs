using System.Diagnostics;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Allocates only test-owned engine volumes, a private network and two Compose projects.</summary>
internal sealed class SyncthingRuntime(string network) : IProcessRunner
{
    private readonly string _executable = new PathExecutableResolver(Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows())
        .Resolve(Environment.GetEnvironmentVariable("ASPIRE_CONTAINER_RUNTIME") ?? "docker");
    private readonly SystemProcessRunner _runner = new();
    private readonly List<string> _refusals = [];
    private readonly List<string> _volumes = [];
    private readonly List<(string Project, string Directory)> _projects = [];
    private bool _networkCreated;

    /// <summary>Gets the unique fixture network name.</summary>
    internal string Network { get; } = network;

    /// <summary>Creates an isolated bridge and makes the pinned image available.</summary>
    internal async Task Prepare(CancellationToken ct)
    {
        if ((await Execute(["image", "inspect", SyncthingComposeProfile.Image], null, ct)).ExitCode != 0)
        {
            await Run(["pull", SyncthingComposeProfile.Image], null, ct);
        }

        await Run(["network", "create", "--internal", Network], null, ct);
        _networkCreated = true;
    }

    /// <summary>Creates a persistent volume owned by the native container user.</summary>
    internal async Task<string> Storage(string name, CancellationToken ct)
    {
        var volume = Network + "-" + name;
        await Run(["volume", "create", volume], null, ct);
        _volumes.Add(volume);
        await Run(["run", "--rm", "--network=none", "--volume", volume + ":/data", "--entrypoint", "/bin/chown",
            SyncthingComposeProfile.Image, "1000:1000", "/data"], null, ct);
        return (await Run(["volume", "inspect", "--format", "{{.Mountpoint}}", volume], null, ct)).Trim();
    }

    /// <summary>Captures a stopped native process for later independent inspection of its exit code and mounted data.</summary>
    internal async Task<string> Refusal(string[] create, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
    {
        var container = (await Run(["create", .. create], environment, ct)).Trim();
        _refusals.Add(container);
        await Run(["start", container], null, ct);
        if ((await Run(["wait", container], null, ct)).Trim() != "65")
        {
            throw new InvalidOperationException("The native service accepted a mismatched identity.");
        }

        return container;
    }

    /// <summary>Starts or replaces an independently published Compose project on the fixture bridge.</summary>
    internal async Task<string> Start(string name, string directory, IReadOnlyDictionary<string, string> secrets, CancellationToken ct)
    {
        var project = Network + "-" + name;
        if (!_projects.Contains((project, directory)))
        {
            var network = $"networks:\n  aspire:\n    external: true\n    name: {Network}\n";
            await File.WriteAllTextAsync(Path.Join(directory, "network.yaml"), network, ct);
            _projects.Add((project, directory));
        }

        return await Replace(name, directory, secrets, ct);
    }

    /// <summary>Replaces a running fixture peer in its originally published project.</summary>
    internal async Task<string> Replace(string name, string directory, IReadOnlyDictionary<string, string> secrets, CancellationToken ct)
    {
        var project = Network + "-" + name;
        await Run([.. Compose(project, directory), "up", "-d", "--force-recreate", "--no-build", "--pull", "never"], secrets, ct);
        return (await Run([.. Compose(project, directory), "ps", "-q", name + "-sync"], secrets, ct)).Trim();
    }

    /// <summary>Runs a successful native operation without printing sensitive output.</summary>
    internal async Task<string> Run(string[] arguments, IReadOnlyDictionary<string, string>? environment, CancellationToken ct)
    {
        var result = await Execute(arguments, environment, ct);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Native {arguments[0]} operation failed with status {result.ExitCode}.");
        }

        return result.StandardOutput;
    }

    /// <summary>Runs a native observation with its exit code.</summary>
    internal Task<ProcessOutput> Execute(string[] arguments, IReadOnlyDictionary<string, string>? environment, CancellationToken ct)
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

        return _runner.Run(start, null, ct);
    }

    /// <inheritdoc />
    Task<ProcessOutput> IProcessRunner.Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken) =>
        Execute([.. startInfo.ArgumentList], null, cancellationToken);

    /// <summary>Removes the resources allocated by this fixture owner.</summary>
    internal async ValueTask Stop()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        foreach (var (project, directory) in _projects.AsEnumerable().Reverse())
        {
            await Run([.. Compose(project, directory), "down", "--volumes"], null, limit.Token);
        }

        foreach (var container in _refusals)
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

    private static string[] Compose(string project, string directory) =>
        ["compose", "--project-name", project, "--file", Path.Join(directory, "docker-compose.yaml"), "--file", Path.Join(directory, "network.yaml")];
}
