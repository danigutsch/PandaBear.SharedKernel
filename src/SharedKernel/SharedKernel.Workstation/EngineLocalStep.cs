using System.Diagnostics;
using System.Text.Json;
using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Checks that the Docker CLI of the account reaches the engine that another account of the host offers at a Unix socket. It checks the owner, the group,
/// and the permissions of the socket, that the engine answers, and which Compose plugin the CLI uses. It changes nothing: what differs belongs to
/// another account or to another step, so it blocks this one.
/// </summary>
internal sealed class EngineLocalStep : IConvergenceStep
{
    private readonly EngineLocalDeclaration _declaration;
    private readonly string _home;
    private readonly bool _isLinux;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The engine.</param>
    /// <param name="home">The absolute home directory of the account.</param>
    /// <param name="isLinux">Whether the host has the <c>stat</c> of Linux, and not the one of macOS.</param>
    /// <param name="runner">Runs <c>stat</c> and the Docker CLI. Give it a time limit.</param>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public EngineLocalStep(EngineLocalDeclaration declaration, string home, bool isLinux, IProcessRunner runner)
    {
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;

        // WHY: The Docker CLI reports a cleaned path, and these are Unix paths on every system that builds them.
        _home = home.TrimEnd('/');
        _isLinux = isLinux;
        _runner = runner;
    }

    /// <inheritdoc />
    public string Name => "engine-local";

    /// <summary>Gets whether the process runs as root.</summary>
    public required bool IsElevated { get; init; }

    /// <summary>Gets what returns whether the account owns a directory. Only a test changes it.</summary>
    public Func<string, bool> IsOwned { get; init; } = static path =>
        !OperatingSystem.IsWindows() && UnixFileStatus.ReadPath(FilePaths.ResolveLinks(path)).IsOwnedByCurrentUser;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        // WHY: Root can use every socket, so its answer says nothing about the account.
        if (IsElevated)
        {
            throw new InvalidOperationException("The engine is for an ordinary account. Run this without administrator rights.");
        }

        // WHY: A program that runs as another account can inherit HOME, and would check the plugin of the wrong account.
        if (!IsOwned(_home))
        {
            throw new InvalidOperationException($"{_home} does not belong to the account that runs this.");
        }

        await RequireSocket(cancellationToken).ConfigureAwait(false);
        _ = await Docker("Asking the engine for its version", ["version", "--format", "{{.Server.Version}}"], cancellationToken).ConfigureAwait(false);
        RequireCompose(await Docker("Listing the plugins of the Docker CLI", ["info", "--format", "{{json .ClientInfo.Plugins}}"], cancellationToken).ConfigureAwait(false));
        return StepObservation.Satisfied();
    }).ConfigureAwait(false);

    private async Task RequireSocket(CancellationToken cancellationToken)
    {
        var path = _declaration.SocketPath;
        string[] format = _isLinux ? ["-c", "%F|%U|%G|%a"] : ["-f", "%HT|%Su|%Sg|%Lp"];
        var startInfo = HostProgram.StartInfo("/usr/bin/stat", [.. format, path]);
        var status = await HostProgram.Output(_runner, startInfo, $"Reading {path}", cancellationToken).ConfigureAwait(false);
        if (status.Trim().Split('|') is not [var type, var owner, var group, var mode] || !type.Equals("socket", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{path} is not a socket.");
        }

        if (owner != _declaration.Owner || group != _declaration.Group || mode != _declaration.Mode)
        {
            throw new InvalidOperationException(
                $"{path} has the owner {owner}, the group {group}, and the mode {mode}, but {_declaration.Owner}, {_declaration.Group}, and {_declaration.Mode} are declared.");
        }
    }

    private void RequireCompose(string output)
    {
        var (path, version) = Compose(output);
        var expected = _declaration.ComposePlugin.StartsWith("~/", StringComparison.Ordinal) ? _home + _declaration.ComposePlugin[1..] : _declaration.ComposePlugin;
        if (path != expected)
        {
            throw new InvalidOperationException(path is null
                ? $"The Docker CLI has no working Compose plugin. {expected} is declared."
                : $"The Docker CLI uses the Compose plugin {path}, but {expected} is declared.");
        }

        if (!Version.TryParse(version?.TrimStart('v').Split('-', '+')[0], out var installed) || installed < Version.Parse(_declaration.MinimumComposeVersion))
        {
            throw new InvalidOperationException($"Compose has the version {version ?? "unknown"}, but {_declaration.MinimumComposeVersion} or later is declared.");
        }
    }

    private static (string? Path, string? Version) Compose(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var plugin in document.RootElement.EnumerateArray())
                {
                    if (Text(plugin, "Name") == "compose" && Text(plugin, "Err") is null)
                    {
                        return (Text(plugin, "Path"), Text(plugin, "Version"));
                    }
                }
            }

            return (null, null);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("The Docker CLI printed a list of plugins that is not understood.");
        }
    }

    private static string? Text(JsonElement plugin, string name) =>
        plugin.ValueKind == JsonValueKind.Object && plugin.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private async Task<string> Docker(string action, string[] arguments, CancellationToken cancellationToken)
    {
        // WHY: --config and --host win over a context and over the variables, which are removed because some have no option.
        var startInfo = HostProgram.StartInfo(
            _declaration.Docker, ["--config", _home + "/.docker", "--host", "unix://" + _declaration.SocketPath, .. arguments]);
        RemoveDockerVariables(startInfo);
        return await HostProgram.Output(_runner, startInfo, action, cancellationToken).ConfigureAwait(false);
    }

    private static void RemoveDockerVariables(ProcessStartInfo startInfo)
    {
        foreach (var name in startInfo.Environment.Keys.Where(static name => name.StartsWith("DOCKER_", StringComparison.Ordinal)).ToArray())
        {
            startInfo.Environment.Remove(name);
        }
    }
}
