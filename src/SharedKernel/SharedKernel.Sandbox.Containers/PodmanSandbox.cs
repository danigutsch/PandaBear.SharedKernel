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
    private volatile bool _isChecked;

    /// <summary>Creates a sandbox that uses the <c>podman</c> program on <c>PATH</c>.</summary>
    public PodmanSandbox()
        : this(PathExecutableResolver.Default)
    {
    }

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
        var start = Start(PodmanArguments.Run(command, name, hosts));
        await CheckEngine(cancellationToken).ConfigureAwait(false);
        try
        {
            // Podman would write the names and addresses of this machine into the container.
            await File.WriteAllTextAsync(hosts, $"127.0.0.1 localhost {PodmanArguments.HostName}\n::1 localhost\n", cancellationToken).ConfigureAwait(false);
            return await Run(start, name, command.Limits, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(hosts);
        }
    }

    private static void Require(ProcessOutput output, string problem)
    {
        if (output.ExitCode != 0)
        {
            throw new InvalidOperationException($"{problem}: {output.StandardError.Trim()}");
        }
    }

    private async Task<SandboxResult> Run(ProcessStartInfo start, string name, SandboxLimits limits, CancellationToken cancellationToken)
    {
        using var output = new KeptOutput(limits.Output);
        using var error = new KeptOutput(limits.Output);
        try
        {
            var exitCode = await new BoundedProcessRunner(limits.Time).RunToStreams(start, output, long.MaxValue, error, long.MaxValue, cancellationToken).ConfigureAwait(false);
            var result = new SandboxResult(exitCode, output.ToText(), error.ToText());
            await CheckEnd(name, result, cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (TimeoutException)
        {
            return new SandboxResult(null, output.ToText(), error.ToText());
        }
        finally
        {
            // When the program was stopped, the container goes on until it is removed.
            await Remove(name).ConfigureAwait(false);
        }
    }

    // The exit code of the program is that of the command only when the container ended with the same one. Podman can fail with any code, or be killed.
    private async Task CheckEnd(string name, SandboxResult result, CancellationToken cancellationToken)
    {
        var state = await Execute(QueryTime, ["--remote=false", "inspect", "--type=container", "--format={{.State.Status}} {{.State.ExitCode}}", name], cancellationToken).ConfigureAwait(false);
        var end = state.StandardOutput.Trim();

        // A container is "stopped" between its end and the cleanup, and "exited" afterwards.
        if (state.ExitCode != 0 || (end != string.Create(CultureInfo.InvariantCulture, $"exited {result.ExitCode}") && end != string.Create(CultureInfo.InvariantCulture, $"stopped {result.ExitCode}")))
        {
            throw new InvalidOperationException($"Podman did not run the command to its end (exit code {result.ExitCode}, container '{end}'): {result.Error.Text.Trim()}");
        }
    }

    private async Task CheckEngine(CancellationToken cancellationToken)
    {
        if (_isChecked)
        {
            return;
        }

        var info = await Execute(QueryTime, ["--remote=false", "info", "--format={{.Host.Security.Rootless}}"], cancellationToken).ConfigureAwait(false);
        Require(info, "Podman does not work");
        if (info.StandardOutput.Trim() != "true")
        {
            throw new InvalidOperationException("The sandbox needs rootless Podman, and this one has root privileges.");
        }

        _isChecked = true;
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
