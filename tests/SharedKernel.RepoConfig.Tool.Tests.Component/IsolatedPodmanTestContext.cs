using System.Diagnostics;
using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Records the private Podman scopes and scripts the local engine without touching the host container store.</summary>
internal sealed class IsolatedPodmanTestContext : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly List<string> _privateRoots = [];
    private readonly List<string> _privateRunRoots = [];
    private readonly Dictionary<int, string> _dnsServers = [];
    private ReadOnlyDirectory? _imageLayerPermissions;
    private string? _imageLayer;

    /// <summary>Creates a fake rootless proc tree and a dummy image store.</summary>
    public IsolatedPodmanTestContext()
    {
        Directory.CreateDirectory(Path.Combine(_directory.Path, "self"));
        File.WriteAllText(Path.Combine(_directory.Path, "self", "status"), "Name:\ttest\nUid:\t1000\t1000\t1000\t1000\n");
        Host = new PodmanDnsHost(Path.Combine(_directory.Path, "podman"), null, _directory.Path, true, Podman);
    }

    /// <summary>Gets the existing directory supplied as the read-only image store.</summary>
    public string ImageStore => _directory.Path;

    /// <summary>Gets the absolute test executable path supplied to the command runner.</summary>
    public string Executable => Path.Combine(_directory.Path, "test-executable");

    /// <summary>Gets the host with scripted inspection and cleanup processes.</summary>
    public PodmanDnsHost Host { get; }

    /// <summary>Gets or sets whether the engine scope check reports a remote service.</summary>
    public bool InvalidScope { get; set; }

    /// <summary>Gets or sets the exact Podman command that returns an error.</summary>
    public string? FailOperation { get; set; }

    /// <summary>Gets or sets whether the fixture removes deliberately retained graph roots on disposal.</summary>
    public bool DeleteRetainedRoots { get; set; } = true;

    /// <summary>Gets or sets how long a run waits for owned processes to exit after teardown, or <see langword="null"/> for the default.</summary>
    public TimeSpan? OwnedProcessWait { get; set; }

    /// <summary>Gets or sets the clock that the run's teardown waits with. The default is <see cref="TimeProvider.System"/>.</summary>
    public TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>Gets the signals the wrapper sent, as <c>NAME PID</c>, in order.</summary>
    public List<string> Signals { get; } = [];

    /// <summary>Gets or sets whether fake DNS daemons keep running when they are signalled.</summary>
    public bool IgnoreSignals { get; set; }

    /// <summary>Gets the observed Podman operations in invocation order.</summary>
    public List<string> Operations { get; } = [];

    /// <summary>Gets the private engine roots observed during verification.</summary>
    public IReadOnlyList<string> Roots => _privateRoots;

    /// <summary>Gets the private run roots observed during verification.</summary>
    public IReadOnlyList<string> RunRoots => _privateRunRoots;

    /// <summary>Runs the opt-in CLI with the given child runner and captures its output.</summary>
    /// <param name="runner">Runner for the child executable.</param>
    /// <param name="arguments">Arguments for the child executable.</param>
    /// <param name="runtimeParent">Optional existing parent of the private runtime root.</param>
    /// <returns>The exit code and captured output.</returns>
    public async Task<(int ExitCode, string Output, string Error)> RunCommand(
        IProcessRunner runner,
        string[]? arguments = null,
        string? runtimeParent = null) =>
        await RunCommand(
            runtimeParent is null ? [] : ["--runtime-parent", runtimeParent],
            [Executable, .. arguments ?? []],
            TestContext.Current.CancellationToken,
            runner);

    /// <summary>Runs the CLI with explicit wrapper options and a direct child executable.</summary>
    /// <param name="options">Options for the wrapper.</param>
    /// <param name="child">The executable and its argument values.</param>
    /// <param name="cancellationToken">Cancels the CLI operation.</param>
    /// <param name="runner">Optional replacement runner for the console mode.</param>
    /// <returns>The exit code and captured CLI output.</returns>
    public async Task<(int ExitCode, string Output, string Error)> RunCommand(
        string[] options,
        string[] child,
        CancellationToken cancellationToken,
        IProcessRunner? runner = null)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var environment = new RepoConfigToolEnvironment(_directory.Path)
        {
            PodmanHost = Host with { Time = Time },
            IsolatedPodmanCommandRunner = runner,
            IsolatedPodmanOwnedProcessWait = OwnedProcessWait,
        };
        var exitCode = await RepoConfigToolRunner.Run(
            ["run-isolated-podman", "--image-store", ImageStore, .. options, "--", .. child],
            output, error, environment, cancellationToken).ConfigureAwait(false);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Adds a live process to the fake proc tree, with its command name, NUL-separated environment and command line.</summary>
    /// <param name="pid">The process identifier.</param>
    /// <param name="name">The command name that <c>comm</c> reports.</param>
    /// <param name="environment">The environment entries, as <c>NAME=value</c>.</param>
    /// <param name="arguments">The command line.</param>
    public void AddProcess(int pid, string name, IEnumerable<string> environment, IEnumerable<string> arguments)
    {
        var process = Directory.CreateDirectory(Path.Combine(_directory.Path, pid.ToString(System.Globalization.CultureInfo.InvariantCulture))).FullName;
        File.WriteAllText(Path.Combine(process, "comm"), name + "\n");
        File.WriteAllText(Path.Combine(process, "environ"), string.Concat(environment.Select(static entry => entry + "\0")));
        File.WriteAllText(Path.Combine(process, "cmdline"), string.Concat(arguments.Select(static argument => argument + "\0")));
    }

    /// <summary>
    /// Adds a live aardvark-dns daemon of the current user to the fake proc tree, configured for the DNS directory below
    /// <paramref name="runRoot"/>, with its PID file in that directory.
    /// </summary>
    /// <param name="pid">The process identifier.</param>
    /// <param name="runRoot">The engine run root whose <c>networks/aardvark-dns</c> directory the daemon uses.</param>
    public void AddDnsServer(int pid, string runRoot)
    {
        var configuration = Directory.CreateDirectory(Path.Combine(runRoot, "networks", "aardvark-dns")).FullName;
        File.WriteAllText(Path.Combine(configuration, "aardvark.pid"), pid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        AddProcess(pid, "aardvark-dns", ["RUST_LOG=info"], ["/usr/lib/podman/aardvark-dns", "--config", configuration, "-p", "53", "run"]);
        var process = Path.Combine(_directory.Path, pid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        File.WriteAllText(Path.Combine(process, "status"), "Name:\taardvark-dns\nUid:\t1000\t1000\t1000\t1000\n");
        File.WriteAllText(
            Path.Combine(process, "stat"),
            $"{pid} (aardvark-dns) S {string.Join(' ', Enumerable.Repeat("0", 18))} 4242 0 0\n");
        _dnsServers[pid] = configuration;
    }

    /// <summary>Gets whether a fake process is still running.</summary>
    /// <param name="pid">The process identifier.</param>
    /// <returns><see langword="true"/> while the process directory exists.</returns>
    public bool IsRunning(int pid) =>
        Directory.Exists(Path.Combine(_directory.Path, pid.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>Removes a process from the fake proc tree, as if it exited.</summary>
    /// <param name="pid">The process identifier.</param>
    public void RemoveProcess(int pid) =>
        Directory.Delete(Path.Combine(_directory.Path, pid.ToString(System.Globalization.CultureInfo.InvariantCulture)), recursive: true);

    /// <summary>Stages one private image layer with a directory the host user cannot write.</summary>
    [UnsupportedOSPlatform("windows")]
    public void StagePrivateImageLayer(ProcessStartInfo child)
    {
        var root = Path.GetDirectoryName(child.Environment["CONTAINERS_STORAGE_CONF"]!)!;
        _imageLayer = Path.Combine(root, "graph", "overlay", "owned-image", "diff");
        Directory.CreateDirectory(_imageLayer);
        File.WriteAllText(Path.Combine(_imageLayer, "image-entry"), "private image bytes");
        _imageLayerPermissions = new ReadOnlyDirectory(_imageLayer);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        RemovePrivateImageLayer();
        if (DeleteRetainedRoots)
        {
            foreach (var root in _privateRoots.Where(Directory.Exists))
            {
                Directory.Delete(root, recursive: true);
            }
        }
        _directory.Dispose();
    }

    private void RemovePrivateImageLayer()
    {
        if (_imageLayer is { } layer)
        {
            if (!OperatingSystem.IsWindows())
            {
                _imageLayerPermissions?.Dispose();
            }
            Directory.Delete(layer, recursive: true);
            _imageLayer = null;
            _imageLayerPermissions = null;
        }
    }

    private PodmanCommandResult Signal(ProcessStartInfo startInfo)
    {
        var arguments = startInfo.ArgumentList.ToArray();
        arguments.Length.ShouldBe(4);
        arguments[0].ShouldBe("-s");
        arguments[2].ShouldBe("--");
        var pid = int.Parse(arguments[3], System.Globalization.CultureInfo.InvariantCulture);
        Signals.Add($"{arguments[1]} {pid}");
        if (!IgnoreSignals && _dnsServers.TryGetValue(pid, out var configuration))
        {
            // WHY: aardvark-dns removes its PID file when a reload finds no configuration and exits; SIGTERM leaves it behind.
            if (arguments[1] == "HUP")
            {
                File.Delete(Path.Combine(configuration, "aardvark.pid"));
            }

            RemoveProcess(pid);
        }

        return new PodmanCommandResult(0, string.Empty, string.Empty);
    }

    private async Task<PodmanCommandResult> Podman(ProcessStartInfo startInfo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Path.GetFileName(startInfo.FileName) == "kill")
        {
            return Signal(startInfo);
        }

        startInfo.ArgumentList[0].ShouldBe("--remote=false");
        var storage = startInfo.Environment["CONTAINERS_STORAGE_CONF"]!;
        var root = Path.GetDirectoryName(storage)!;
        var graph = Path.Combine(root, "graph");
        const string runRootPrefix = "runroot = \"";
        var storageLines = await File.ReadAllLinesAsync(storage, ct).ConfigureAwait(false);
        var runRootLine = storageLines.Single(line => line.StartsWith(runRootPrefix, StringComparison.Ordinal));
        var runRoot = runRootLine[runRootPrefix.Length..^1].Replace(@"\\", @"\", StringComparison.Ordinal);
        if (!_privateRoots.Contains(root, StringComparer.Ordinal))
        {
            _privateRoots.Add(root);
            _privateRunRoots.Add(runRoot);
        }
        var arguments = string.Join(' ', startInfo.ArgumentList.Skip(1));
        Operations.Add(arguments);
        if (string.Equals(arguments, "image rm --all", StringComparison.Ordinal) && FailOperation != arguments)
        {
            RemovePrivateImageLayer();
        }
        var output = arguments switch
        {
            "info --format {{.Host.ServiceIsRemote}}" => "false\n",
            "info --format {{.Host.Security.Rootless}}" => "true\n",
            "info --format {{.Store.RunRoot}}" => runRoot + "\n",
            "ps --quiet" or "ps --all --quiet" => string.Empty,
            "network ls --format {{.Name}}" => "podman\n",
            "pod rm --all --force --time 0" or "rm --all --force --time 0"
                or "network prune --force" or "volume rm --all --force" or "image rm --all" => string.Empty,
            _ when arguments.StartsWith("info --format {{.Host.ServiceIsRemote}}\n", StringComparison.Ordinal) =>
                InvalidScope ? "true\n" : $"false\ntrue\n{graph}\n{runRoot}\nnetavark\n{storage}\n{Path.Combine(graph, "volumes")}\n",
            _ => throw new InvalidOperationException($"Unexpected Podman operation: {arguments}"),
        };
        return string.Equals(arguments, FailOperation, StringComparison.Ordinal)
            ? new PodmanCommandResult(125, string.Empty, "raw engine output")
            : new PodmanCommandResult(0, output, string.Empty);
    }
}
