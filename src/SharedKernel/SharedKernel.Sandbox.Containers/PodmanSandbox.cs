using System.Diagnostics;
using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Sandbox.Containers;

/// <summary>Runs each command in its own rootless Podman container on Linux, which is removed afterwards.</summary>
/// <param name="executables">Finds the <c>podman</c> program.</param>
public sealed class PodmanSandbox(IExecutableResolver executables) : ICommandSandbox
{
    private static readonly TimeSpan QueryTime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan DownloadTime = TimeSpan.FromMinutes(30);
    private volatile string? _storage;

    /// <summary>Creates a sandbox that uses the <c>podman</c> program on <c>PATH</c>.</summary>
    public PodmanSandbox()
        : this(PathExecutableResolver.Default)
    {
    }

    /// <summary>Gets how the proxy of a restore command reaches the hosts on its list. Tests replace the network of this machine.</summary>
    internal RestoreUpstream Upstream { get; init; } = RestoreUpstream.Network;

    /// <inheritdoc />
    public async Task Prepare(string image, CancellationToken cancellationToken)
    {
        PodmanArguments.CheckImage(image);
        await CheckEngine(cancellationToken).ConfigureAwait(false);
        var found = await Execute(QueryTime, ["--remote=false", "image", "exists", image], cancellationToken).ConfigureAwait(false);
        if (found.ExitCode == 1)
        {
            found = await Execute(DownloadTime, ["--remote=false", "pull", "--quiet", image], cancellationToken).ConfigureAwait(false);
        }

        Require(found, "Podman could not provide the image");
    }

    /// <inheritdoc />
    public async Task<SandboxResult> Run(SandboxCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var name = $"sandbox-{Guid.NewGuid():N}";
        var hosts = Path.Join(Path.GetTempPath(), name);
        RestoreProxy? proxy = null;
        try
        {
            // WHY: Inside the try, so that the proxy also ends when the command is not valid or the engine is not usable.
            proxy = command.Access is SandboxAccess.Restore ? RestoreProxy.Start(command.RestoreHosts, Upstream) : null;
            var start = Start(PodmanArguments.Run(command, name, hosts, proxy?.Port));
            var disk = DiskWatch.For(command, await CheckEngine(cancellationToken).ConfigureAwait(false));
            disk.CheckStart();

            // WHY: Podman would write the names and addresses of this machine into the container.
            await File.WriteAllTextAsync(hosts, $"127.0.0.1 localhost {PodmanArguments.HostName}\n::1 localhost\n", cancellationToken).ConfigureAwait(false);
            var result = await Run(start, name, command.Limits, disk, cancellationToken).ConfigureAwait(false);
            return proxy is null ? result : result with { Denials = proxy.Denials };
        }
        finally
        {
            File.Delete(hosts);
            if (proxy is not null)
            {
                await proxy.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static void Require(ProcessOutput output, string problem)
    {
        if (output.ExitCode != 0)
        {
            throw new InvalidOperationException($"{problem}: {output.StandardError.Trim()}");
        }
    }

    private async Task<SandboxResult> Run(ProcessStartInfo start, string name, SandboxLimits limits, DiskWatch disk, CancellationToken cancellationToken)
    {
        using var output = new KeptOutput(limits.Output);
        using var error = new KeptOutput(limits.Output);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var watch = Task.Run(async () => await disk.Watch(DiskWatch.Interval, stop).ConfigureAwait(false), CancellationToken.None);
        try
        {
            var exitCode = await new BoundedProcessRunner(limits.Time).RunToStreams(start, output, long.MaxValue, error, long.MaxValue, stop.Token).ConfigureAwait(false);
            var result = new SandboxResult(exitCode, output.ToText(), error.ToText());
            await CheckEnd(name, result, cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (OperationCanceledException) when (disk.IsReached)
        {
            return new SandboxResult(null, output.ToText(), error.ToText()) { DiskLimitReached = true };
        }
        catch (TimeoutException)
        {
            return new SandboxResult(null, output.ToText(), error.ToText());
        }
        finally
        {
            // WHY: When the program was stopped, the container goes on until it is removed. A failed watch is reported after the removal.
            try
            {
                await stop.CancelAsync().ConfigureAwait(false);
                await watch.ConfigureAwait(false);
            }
            finally
            {
                await Remove(name).ConfigureAwait(false);
            }
        }
    }

    // The exit code of the program is that of the command only when the container ended with the same one. Podman can fail with any code, or be killed.
    private async Task CheckEnd(string name, SandboxResult result, CancellationToken cancellationToken)
    {
        var state = await Execute(QueryTime, ["--remote=false", "inspect", "--type=container", "--format={{.State.Status}} {{.State.ExitCode}}", name], cancellationToken).ConfigureAwait(false);
        var end = state.StandardOutput.Trim();

        // WHY: A container is "stopped" between its end and the cleanup, and "exited" afterwards.
        if (state.ExitCode != 0 || (end != string.Create(CultureInfo.InvariantCulture, $"exited {result.ExitCode}") && end != string.Create(CultureInfo.InvariantCulture, $"stopped {result.ExitCode}")))
        {
            throw new InvalidOperationException($"Podman did not run the command to its end (exit code {result.ExitCode}, container '{end}'): {result.Error.Text.Trim()}");
        }
    }

    // Returns the directory where Podman keeps containers, which holds the changes to an isolated home directory.
    private async Task<string> CheckEngine(CancellationToken cancellationToken)
    {
        if (_storage is { } storage)
        {
            return storage;
        }

        var info = await Execute(QueryTime, ["--remote=false", "info", "--format={{.Host.Security.Rootless}}\n{{.Store.GraphRoot}}"], cancellationToken).ConfigureAwait(false);
        Require(info, "Podman does not work");
        var lines = info.StandardOutput.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines is not ["true", ..])
        {
            throw new InvalidOperationException("The sandbox needs rootless Podman, and this one has root privileges.");
        }

        if (lines is not [_, var root] || !Path.IsPathFullyQualified(root))
        {
            throw new InvalidOperationException("Podman does not say where it keeps containers.");
        }

        _storage = root;
        return root;
    }

    private async Task Remove(string name) =>
        Require(await Execute(QueryTime, ["--remote=false", "rm", "--force", "--time=0", "--ignore", name], CancellationToken.None).ConfigureAwait(false), $"The container {name} could not be removed");

    private async Task<ProcessOutput> Execute(TimeSpan time, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        try
        {
            return await new BoundedProcessRunner(time).Run(Start(arguments), null, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new InvalidOperationException("Podman did not answer in time.", exception);
        }
    }

    private ProcessStartInfo Start(IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(executables.Find("podman") ?? throw new InvalidOperationException("The sandbox needs podman, and no PATH directory contains it."), arguments);
        PodmanEnvironment.Apply(start);
        return start;
    }
}
