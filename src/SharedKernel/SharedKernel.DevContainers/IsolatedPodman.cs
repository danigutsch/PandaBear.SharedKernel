using System.Diagnostics;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.DevContainers;

/// <summary>Runs a trusted test command with private local rootless Podman storage and networking.</summary>
public static class IsolatedPodman
{
    private const string DefaultNetwork = "podman";
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Starts <paramref name="command"/> with private Podman configuration and cleans up the owned engine before returning.
    /// </summary>
    /// <param name="host">Host details and bounded runner for local Podman probes and cleanup.</param>
    /// <param name="imageStore">Absolute path of an existing overlay image store, mounted as an additional read-only store.</param>
    /// <param name="networkHelper">The installed rootless network helper, <c>pasta</c> or <c>slirp4netns</c>.</param>
    /// <param name="command">The trusted local executable, arguments, working directory, stream settings, and environment.
    /// The wrapper copies those settings for each run and starts the command as the current user without shell execution.
    /// The child always runs with <see cref="ProcessEnvironment.BuildServerOptOut"/>, so a build leaves no server behind.
    /// </param>
    /// <param name="runner">Process runner for the test command.</param>
    /// <param name="output">Receives the child's standard output.</param>
    /// <param name="error">Receives the child's standard error and engine diagnostics.</param>
    /// <param name="cancellationToken">Cancels the test and starts bounded cleanup.</param>
    /// <returns>The child's exit code, or 1 when preflight or cleanup fails and the child had no failure.</returns>
    /// <exception cref="ArgumentException">The image-store path, executable path, network helper, or child execution settings are invalid.</exception>
    /// <exception cref="InvalidOperationException">Local rootless Podman or the private engine scope could not be verified.</exception>
    /// <exception cref="IOException">The private configuration could not be created or read.</exception>
    /// <exception cref="UnauthorizedAccessException">The private configuration could not be created or read.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the test.</exception>
    public static async Task<int> Run(
        PodmanDnsHost host,
        string imageStore,
        string networkHelper,
        ProcessStartInfo command,
        IProcessRunner runner,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken) =>
        await Run(host, imageStore, networkHelper, null, command, runner, output, error, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Runs a command with private Podman storage and an optional separate parent for transient engine state.
    /// </summary>
    /// <param name="host">Host details and bounded runner for local Podman probes and cleanup.</param>
    /// <param name="imageStore">Absolute path of an existing overlay image store, mounted as an additional read-only store.</param>
    /// <param name="networkHelper">The installed rootless network helper.</param>
    /// <param name="runtimeParent">
    /// An existing absolute directory in which the wrapper creates a private runtime directory, or <see langword="null"/>
    /// to keep runtime state alongside the private overlay graph. The wrapper owns only its generated subdirectory. A
    /// child that does not set <c>TESTINGPLATFORM_PIPE_DIRECTORY</c> receives a new owner-only pipe directory here, or
    /// under <c>/tmp</c> without a parent, which teardown removes.
    /// </param>
    /// <param name="command">The trusted local executable, arguments, working directory, stream settings, and environment.</param>
    /// <param name="runner">Process runner for the test command.</param>
    /// <param name="output">Receives the child's standard output.</param>
    /// <param name="error">Receives the child's standard error and engine diagnostics.</param>
    /// <param name="cancellationToken">Cancels the test and starts bounded cleanup.</param>
    /// <returns>The child's exit code, or 1 when preflight or cleanup fails and the child had no failure.</returns>
    /// <exception cref="ArgumentNullException">A required host, command, runner or writer is null.</exception>
    /// <exception cref="ArgumentException">An engine path, network helper or child execution setting is invalid.</exception>
    /// <exception cref="InvalidOperationException">Local rootless Podman or the private engine scope could not be verified.</exception>
    /// <exception cref="IOException">The private configuration could not be created or read.</exception>
    /// <exception cref="UnauthorizedAccessException">The private configuration could not be created or read.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the test.</exception>
    public static async Task<int> Run(
        PodmanDnsHost host,
        string imageStore,
        string networkHelper,
        string? runtimeParent,
        ProcessStartInfo command,
        IProcessRunner runner,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken) =>
        await Run(host, imageStore, networkHelper, runtimeParent, null, command, runner, output, error, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs a command with an isolated engine and optionally verifies a caller-owned user systemd slice.</summary>
    /// <param name="host">Host details and bounded runner for local probes and cleanup.</param>
    /// <param name="imageStore">Absolute path of the existing additional read-only image store.</param>
    /// <param name="networkHelper">Installed rootless network helper.</param>
    /// <param name="runtimeParent">Optional existing parent for the generated engine runtime directory.</param>
    /// <param name="cgroupParentSlice">
    /// An active, capped user systemd slice containing the launcher, or <see langword="null"/> for existing behavior.
    /// A cooperative child supplies the same parent to Podman when creating its containers. Verification samples
    /// observed live payload and conmon processes and cannot account for processes that finish between observations.
    /// </param>
    /// <param name="command">The trusted local executable and its arguments and environment.</param>
    /// <param name="runner">Process runner for the test command.</param>
    /// <param name="output">Receives the child standard output.</param>
    /// <param name="error">Receives the child standard error and verification or cleanup diagnostics.</param>
    /// <param name="cancellationToken">Cancels the test and starts bounded cleanup.</param>
    /// <returns>The child exit code, or 1 when engine preflight or cleanup fails and the child had no failure.</returns>
    /// <exception cref="ArgumentNullException">A required host, command, runner or writer is null.</exception>
    /// <exception cref="ArgumentException">An engine path, network helper, slice name or child execution setting is invalid.</exception>
    /// <exception cref="InvalidOperationException">The private engine, selected budget or live placement could not be verified.</exception>
    /// <exception cref="IOException">The private configuration could not be created or read.</exception>
    /// <exception cref="UnauthorizedAccessException">The private configuration could not be created or read.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the test.</exception>
    public static async Task<int> Run(
        PodmanDnsHost host,
        string imageStore,
        string networkHelper,
        string? runtimeParent,
        string? cgroupParentSlice,
        ProcessStartInfo command,
        IProcessRunner runner,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken) =>
        await Run(host, imageStore, networkHelper, runtimeParent, cgroupParentSlice, command, runner, output, error, null, null, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Runs a command with an isolated engine, like the overload without teardown reporting, and reports whether the private engine
    /// was torn down, independently of the child's outcome or cancellation.
    /// </summary>
    /// <param name="host">Host details and bounded runner for local probes and cleanup.</param>
    /// <param name="imageStore">Absolute path of the existing additional read-only image store.</param>
    /// <param name="networkHelper">Installed rootless network helper, <c>pasta</c> or <c>slirp4netns</c>.</param>
    /// <param name="runtimeParent">Optional existing parent for the generated engine runtime directory.</param>
    /// <param name="cgroupParentSlice">An active, capped user systemd slice containing the launcher, or <see langword="null"/>.</param>
    /// <param name="command">The trusted local executable and its arguments and environment.</param>
    /// <param name="runner">Process runner for the test command.</param>
    /// <param name="output">Receives the child standard output.</param>
    /// <param name="error">Receives the child standard error and verification or cleanup diagnostics.</param>
    /// <param name="reportTeardown">
    /// Receives <see langword="true"/> once the private engine and its files are removed, or <see langword="false"/> when they are
    /// retained; called once before the method returns, or <see langword="null"/> to report nothing.
    /// </param>
    /// <param name="ownedProcessWait">
    /// How long teardown waits for the engine's own processes to exit after a child that ran to its own exit, or
    /// <see langword="null"/> for 30 seconds.
    /// </param>
    /// <param name="cancellationToken">Cancels the test and starts bounded cleanup.</param>
    /// <returns>The child exit code, or 1 when engine preflight or cleanup fails and the child had no failure.</returns>
    /// <exception cref="ArgumentNullException">A required host, command, runner, or writer is null.</exception>
    /// <exception cref="ArgumentException">An engine path, network helper, slice name, or child execution setting is invalid.</exception>
    /// <exception cref="InvalidOperationException">The private engine, selected budget, or live placement could not be verified.</exception>
    /// <exception cref="IOException">The private configuration could not be created or read.</exception>
    /// <exception cref="UnauthorizedAccessException">The private configuration could not be created or read.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the test.</exception>
    public static async Task<int> Run(
        PodmanDnsHost host,
        string imageStore,
        string networkHelper,
        string? runtimeParent,
        string? cgroupParentSlice,
        ProcessStartInfo command,
        IProcessRunner runner,
        TextWriter output,
        TextWriter error,
        Action<bool>? reportTeardown,
        TimeSpan? ownedProcessWait,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(host.RunProcess);
        ArgumentException.ThrowIfNullOrWhiteSpace(imageStore);
        ArgumentException.ThrowIfNullOrWhiteSpace(host.ProcRoot);
        if (!host.IsLinux || host.PodmanExecutable is null || !Path.IsPathFullyQualified(host.PodmanExecutable))
        {
            throw new InvalidOperationException("An isolated engine requires local rootless Podman on Linux.");
        }
        if (!Path.IsPathFullyQualified(imageStore) || !Directory.Exists(imageStore) || !Path.IsPathFullyQualified(command.FileName))
        {
            throw new ArgumentException("An isolated engine requires an existing absolute image-store path and an absolute executable path.");
        }
        if (networkHelper is not ("pasta" or "slirp4netns"))
        {
            throw new ArgumentException("Use pasta or slirp4netns as the rootless network helper.", nameof(networkHelper));
        }
        if (command.UseShellExecute || command.UserName.Length != 0)
        {
            throw new ArgumentException("The isolated test command must run directly as the current user.", nameof(command));
        }
        if (runtimeParent is not null)
        {
            if (!Path.IsPathFullyQualified(runtimeParent) || !Directory.Exists(runtimeParent))
            {
                throw new ArgumentException("The runtime parent must be an existing absolute directory.", nameof(runtimeParent));
            }
            runtimeParent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(runtimeParent));
            if (File.GetAttributes(runtimeParent).HasFlag(FileAttributes.ReparsePoint))
            {
                throw new ArgumentException("The runtime parent must not be a symbolic link.", nameof(runtimeParent));
            }
        }

        // WORKAROUND: Microsoft.Testing.Platform puts its sockets under TMPDIR, which can be too deep for a socket path. A child that does
        // not choose a pipe directory gets a short private one, checked before the engine starts.
        var pipeParent = runtimeParent ?? TestPlatformPipeDirectory.DefaultParent;
        if (!OperatingSystem.IsWindows() && TestPlatformPipeDirectory.IsNeeded(command))
        {
            TestPlatformPipeDirectory.VerifyLength(pipeParent);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var budget = cgroupParentSlice is null ? null
            : await IsolatedPodmanCgroupBudget.Resolve(host, cgroupParentSlice, cancellationToken).ConfigureAwait(false);
        var child = CopyCommand(command);
        var workspace = new Workspace(Path.GetFullPath(imageStore), networkHelper, runtimeParent);
        var privateHost = host with
        {
            RunProcess = async (startInfo, ct) =>
            {
                workspace.SetEnvironment(startInfo);
                return await host.RunProcess(startInfo, ct).ConfigureAwait(false);
            }
        };
        TestPlatformPipeDirectory? pipes = null;
        var verified = false;
        var cleaned = false;
        var pipesRemoved = true;
        var childTimedOut = false;
        var childCompleted = false;
        var exitCode = 1;
        try
        {
            await workspace.WriteConfiguration(cancellationToken).ConfigureAwait(false);
            await workspace.Verify(privateHost, cancellationToken).ConfigureAwait(false);
            verified = true;
            if (await PodmanDnsPreflight.Run(privateHost, quiet: true, output, error, cancellationToken).ConfigureAwait(false) == 0)
            {
                workspace.SetEnvironment(child);
                // WHY: a compiler server, MSBuild node or MSBuild server that the child started would inherit the private engine
                // configuration, outlive the child and fail the quiescence check.
                ProcessEnvironment.DisableBuildServers(child);
                if (!OperatingSystem.IsWindows() && TestPlatformPipeDirectory.IsNeeded(child))
                {
                    pipes = TestPlatformPipeDirectory.Create(pipeParent);
                    pipes.SetEnvironment(child);
                }

                ProcessOutput result;
                try
                {
                    result = budget is null
                        ? await runner.Run(child, forward: null, cancellationToken).ConfigureAwait(false)
                        : await budget.Run(child, runner, workspace.VerifyFiles, async (arguments, ct) => await RunBoundedQuery(privateHost, arguments, ct).ConfigureAwait(false),
                            error, cancellationToken).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    childTimedOut = true;
                    throw;
                }
                await output.WriteAsync(result.StandardOutput.AsMemory(), cancellationToken).ConfigureAwait(false);
                await error.WriteAsync(result.StandardError.AsMemory(), cancellationToken).ConfigureAwait(false);
                exitCode = result.ExitCode;
                childCompleted = true;
            }
        }
        finally
        {
            if (verified)
            {
                // WHY: only a child that ran to its own exit promises a quiescent engine; a stopped one keeps the forced-stop teardown.
                var quiescence = childCompleted ? workspace.Quiescence(host.ProcRoot, host.Time) : null;
                cleaned = await TryCleanup(
                    workspace, privateHost, output, error, childTimedOut, quiescence,
                    ownedProcessWait ?? IsolatedPodmanQuiescence.DefaultOwnedProcessWait).ConfigureAwait(false);
            }
            if (pipes is not null)
            {
                pipesRemoved = await TryDeletePipes(pipes, error).ConfigureAwait(false);
            }
            reportTeardown?.Invoke(cleaned);
            if (!cleaned)
            {
                var message = $"run-isolated-podman: retained private engine files at {ControlCharacters.Escape(workspace.Root)}.";
                await error.WriteLineAsync(message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
                if (workspace.RuntimeCreated && Path.Exists(workspace.RuntimeRoot))
                {
                    var runtimeMessage =
                        $"run-isolated-podman: retained private runtime files at {ControlCharacters.Escape(workspace.RuntimeRoot)}.";
                    await error.WriteLineAsync(runtimeMessage.AsMemory(), CancellationToken.None).ConfigureAwait(false);
                }
            }
        }

        return (cleaned && pipesRemoved) || exitCode != 0 ? exitCode : 1;
    }

    private static ProcessStartInfo CopyCommand(ProcessStartInfo source)
    {
        var copy = new ProcessStartInfo(source.FileName, source.Arguments)
        {
            WorkingDirectory = source.WorkingDirectory,
            RedirectStandardInput = source.RedirectStandardInput,
            RedirectStandardOutput = source.RedirectStandardOutput,
            RedirectStandardError = source.RedirectStandardError,
            StandardInputEncoding = source.StandardInputEncoding,
            StandardOutputEncoding = source.StandardOutputEncoding,
            StandardErrorEncoding = source.StandardErrorEncoding,
        };
        foreach (var argument in source.ArgumentList)
        {
            copy.ArgumentList.Add(argument);
        }
        copy.Environment.Clear();
        foreach (var (name, value) in source.Environment)
        {
            copy.Environment.Add(name, value);
        }
        return copy;
    }

    private static async Task<bool> TryDeletePipes(TestPlatformPipeDirectory pipes, TextWriter error)
    {
        try
        {
            pipes.Delete();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            var message = $"run-isolated-podman: retained private test platform pipe directory at {ControlCharacters.Escape(pipes.Path)}. "
                + ControlCharacters.Escape(exception.Message);
            await error.WriteLineAsync(message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return false;
        }
    }

    private static async Task<bool> TryCleanup(
        Workspace workspace, PodmanDnsHost host, TextWriter output, TextWriter error, bool childTimedOut,
        IsolatedPodmanQuiescence? quiescence, TimeSpan ownedProcessWait)
    {
        using var deadline = new CancellationTokenSource(CleanupTimeout);
        try
        {
            await workspace.Verify(host, deadline.Token).ConfigureAwait(false);
            await Query(host, ["pod", "rm", "--all", "--force", "--time", "0"], deadline.Token).ConfigureAwait(false);
            await RemoveContainers(workspace, host, childTimedOut, deadline.Token).ConfigureAwait(false);
            await Query(host, ["network", "prune", "--force"], deadline.Token).ConfigureAwait(false);
            await Query(host, ["volume", "rm", "--all", "--force"], deadline.Token).ConfigureAwait(false);

            var containers = await Query(host, ["ps", "--all", "--quiet"], deadline.Token).ConfigureAwait(false);
            var networks = await Query(host, ["network", "ls", "--format", "{{.Name}}"], deadline.Token).ConfigureAwait(false);
            if (containers.Length != 0 || !string.Equals(networks, DefaultNetwork, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The private engine still has containers or user-defined networks.");
            }

            // WHY: the DNS check below counts a daemon that outlived its containers as stale, so a completed run ends its own first.
            if (quiescence is not null
                && await quiescence.EndDnsServers(workspace.RunRoot, async (name, pid, ct) => await Signal(host, name, pid, ct).ConfigureAwait(false), deadline.Token)
                    .ConfigureAwait(false) is { } dnsReport)
            {
                await error.WriteLineAsync($"run-isolated-podman: {dnsReport}").ConfigureAwait(false);
            }

            if (await PodmanDnsPreflight.Run(host, quiet: true, output, error, deadline.Token).ConfigureAwait(false) != 0)
            {
                return false;
            }

            workspace.VerifyFiles();
            await Query(host, ["image", "rm", "--all"], deadline.Token).ConfigureAwait(false);
            if (quiescence is not null)
            {
                // WHY: a late caller of the private engine, such as an orchestrator that inspects a container while it shuts down,
                // recreates the engine paths if they are removed under it, so the files stay until every owned process is gone.
                await quiescence.WaitForOwnedExit(ownedProcessWait, deadline.Token).ConfigureAwait(false);
            }

            workspace.Delete();
            if (quiescence is not null)
            {
                await quiescence.VerifyRemoved(deadline.Token).ConfigureAwait(false);
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or TimeoutException or OperationCanceledException)
        {
            var message = exception is OperationCanceledException ? "The cleanup deadline expired." : exception.Message;
            await error.WriteLineAsync($"run-isolated-podman: cleanup failed. {ControlCharacters.Escape(message)}").ConfigureAwait(false);
            return false;
        }
    }

    private static async Task<bool> Signal(PodmanDnsHost host, string name, int pid, CancellationToken cancellationToken)
    {
        var kill = new PathExecutableResolver(string.Concat("/usr/bin", Path.PathSeparator, "/bin"), isWindows: false).Find("kill");
        if (kill is null)
        {
            return false;
        }

        var startInfo = new ProcessStartInfo(kill)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { "-s", name, "--", pid.ToString(System.Globalization.CultureInfo.InvariantCulture) })
        {
            startInfo.ArgumentList.Add(argument);
        }

        ProcessEnvironment.RemoveForgeTokens(startInfo);
        var completed = await host.RunProcess(startInfo, cancellationToken).ConfigureAwait(false);
        return completed.ExitCode == 0;
    }

    private static async Task RemoveContainers(
        Workspace workspace, PodmanDnsHost host, bool childTimedOut, CancellationToken cancellationToken)
    {
        string[] arguments = ["rm", "--all", "--force", "--time", "0"];
        var result = await RunBoundedQuery(host, arguments, cancellationToken).ConfigureAwait(false);
        if (childTimedOut && result.ExitCode != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await workspace.Verify(host, cancellationToken).ConfigureAwait(false);
            workspace.VerifyFiles();
            await Query(host, arguments, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (result.ExitCode != 0)
        {
            throw QueryFailure(arguments[0]);
        }
    }

    private static async Task<string> Query(PodmanDnsHost host, string[] arguments, CancellationToken cancellationToken)
    {
        var result = await RunBoundedQuery(host, arguments, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.StandardOutput.TrimEnd('\r', '\n') : throw QueryFailure(arguments[0]);
    }

    private static async Task<PodmanCommandResult> RunBoundedQuery(
        PodmanDnsHost host, string[] arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo(host.PodmanExecutable!)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("--remote=false");
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        var result = await host.RunProcess(startInfo, cancellationToken).ConfigureAwait(false);
        if (result.StandardOutput.Length > 1_048_576 || result.StandardError.Length > 1_048_576)
        {
            throw QueryFailure(arguments[0]);
        }

        return result;
    }

    private static InvalidOperationException QueryFailure(string operation) =>
        new($"Local Podman could not complete the '{operation}' operation for the private engine.");

    private sealed class Workspace
    {
        private const string TemporaryDirectoryPrefix = "sharedkernel-podman-";
        private const string ScopeFormat = "{{.Host.ServiceIsRemote}}\n{{.Host.Security.Rootless}}\n{{.Store.GraphRoot}}\n{{.Store.RunRoot}}\n{{.Host.NetworkBackend}}\n{{.Store.ConfigFile}}\n{{.Store.VolumePath}}";
        private static readonly string[] AmbientContainerVariables =
        [
            "CONTAINER_CONNECTION", "CONTAINER_HOST", "CONTAINERS_CONF_OVERRIDE", "DOCKER_CONTEXT", "DOCKER_HOST", "STORAGE_DRIVER", "STORAGE_OPTS"
        ];

        private readonly string _graph;
        private readonly string _run;
        private readonly string _storageConfig;
        private readonly string _engineConfig;
        private readonly string _expectedStorage;
        private readonly string _expectedEngine;
        private readonly string[] _privateDirectories;
        private readonly string _volumes;
        private readonly string? _runtimeParent;

        public Workspace(string imageStore, string networkHelper, string? runtimeParent)
        {
            var storeValue = QuotePath(imageStore);
            _runtimeParent = runtimeParent;
            Root = Directory.CreateTempSubdirectory(TemporaryDirectoryPrefix).FullName;
            RuntimeRoot = runtimeParent is null
                ? Root
                : Path.Combine(runtimeParent, TemporaryDirectoryPrefix + Path.GetRandomFileName());
            _graph = Path.Combine(Root, "graph");
            _run = Path.Combine(RuntimeRoot, "run");
            _storageConfig = Path.Combine(Root, "storage.conf");
            _engineConfig = Path.Combine(Root, "containers.conf");
            var temp = Path.Combine(RuntimeRoot, "libpod");
            var state = Path.Combine(_graph, "libpod");
            _volumes = Path.Combine(_graph, "volumes");
            var networks = Path.Combine(HasSeparateRuntime ? RuntimeRoot : _graph, "networks");
            _privateDirectories = [Root, _graph, _run, temp, state, _volumes, networks];
            _expectedStorage = $"""
                [storage]
                driver = "overlay"
                graphroot = {QuotePath(_graph)}
                rootless_storage_path = {QuotePath(_graph)}
                runroot = {QuotePath(_run)}
                [storage.options]
                additionalimagestores = [{storeValue}]
                """;
            _expectedEngine = $"""
                [engine]
                lock_type = "file"
                tmp_dir = {QuotePath(temp)}
                static_dir = {QuotePath(state)}
                volume_path = {QuotePath(_volumes)}
                [network]
                network_backend = "netavark"
                network_config_dir = {QuotePath(networks)}
                default_rootless_network_cmd = "{networkHelper}"
                """;
        }

        public string Root { get; }

        public string RuntimeRoot { get; }

        public string RunRoot => _run;

        public bool HasSeparateRuntime => _runtimeParent is not null;

        public bool RuntimeCreated { get; private set; }

        public async Task WriteConfiguration(CancellationToken ct)
        {
            if (_runtimeParent is { } runtimeParent)
            {
                VerifyDirectory(runtimeParent);
                if (Path.Exists(RuntimeRoot))
                {
                    throw new IOException("The private runtime directory already exists.");
                }
                if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(RuntimeRoot);
                }
                else
                {
                    Directory.CreateDirectory(RuntimeRoot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
                VerifyDirectory(RuntimeRoot);
                RuntimeCreated = true;
            }
            foreach (var directory in _privateDirectories)
            {
                Directory.CreateDirectory(directory);
            }
            await File.WriteAllTextAsync(_storageConfig, _expectedStorage, ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(_engineConfig, _expectedEngine, ct).ConfigureAwait(false);
        }

        public IsolatedPodmanQuiescence Quiescence(string procRoot, TimeProvider time) => new(
            procRoot,
            ["CONTAINERS_CONF=" + _engineConfig, "CONTAINERS_STORAGE_CONF=" + _storageConfig],
            HasSeparateRuntime ? [Root, RuntimeRoot] : [Root],
            time);

        public void SetEnvironment(ProcessStartInfo startInfo)
        {
            ProcessEnvironment.RemoveForgeTokens(startInfo);
            ProcessEnvironment.Remove(startInfo, AmbientContainerVariables);
            startInfo.Environment["CONTAINERS_STORAGE_CONF"] = _storageConfig;
            startInfo.Environment["CONTAINERS_CONF"] = _engineConfig;
            startInfo.Environment["ASPIRE_CONTAINER_RUNTIME"] = "podman";
        }

        public async Task Verify(PodmanDnsHost host, CancellationToken ct)
        {
            VerifyFiles();
            var actual = await Query(host, ["info", "--format", ScopeFormat], ct).ConfigureAwait(false);
            var expected = $"false\ntrue\n{_graph}\n{_run}\nnetavark\n{_storageConfig}\n{_volumes}";
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Podman did not report the expected local rootless engine and private paths.");
            }
        }

        public void VerifyFiles()
        {
            if (_runtimeParent is { } runtimeParent)
            {
                VerifyDirectory(runtimeParent);
                VerifyDirectory(RuntimeRoot);
            }
            foreach (var directory in _privateDirectories)
            {
                VerifyDirectory(directory);
            }
            VerifyConfig(_storageConfig, _expectedStorage);
            VerifyConfig(_engineConfig, _expectedEngine);
        }

        public void Delete()
        {
            VerifyDirectory(Root);
            if (_runtimeParent is { } runtimeParent)
            {
                VerifyDirectory(runtimeParent);
                VerifyDirectory(RuntimeRoot);
                Directory.Delete(RuntimeRoot, recursive: true);
            }
            Directory.Delete(Root, recursive: true);
        }

        private static void VerifyDirectory(string directory)
        {
            var attributes = File.GetAttributes(directory);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            {
                throw new InvalidOperationException("A private engine directory was replaced.");
            }
        }

        private static void VerifyConfig(string path, string expected)
        {
            var file = new FileInfo(path);
            if ((file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0
                || file.Length != System.Text.Encoding.UTF8.GetByteCount(expected)
                || !string.Equals(File.ReadAllText(path), expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("A private engine configuration file changed.");
            }
        }

        private static string QuotePath(string path)
        {
            if (path.Contains('$', StringComparison.Ordinal) || path.Any(char.IsControl))
            {
                throw new ArgumentException("Podman paths cannot contain environment substitutions or control characters.");
            }

            return $"\"{path.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
        }
    }
}
