using System.Text;
using System.Text.Json;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Keeps one named Podman connection of an account that reaches an engine through SSH. A connection of the same name with another address or
/// another identity file is replaced, and every other connection stays. The step is blocked until <c>.ssh/known_hosts</c> of the account pins
/// a key of the SSH server, because Podman records the key of an unknown server without a question, and while the SSH configuration of the
/// account or of the system can give that server another name. It only reads these files. It neither connects to the engine nor reads the
/// identity file, and it needs no elevation.
/// </summary>
public sealed class EngineClientStep : IConvergenceStep
{
    private readonly EngineClientDeclaration _declaration;
    private readonly string _home;
    private readonly string _identity;
    private readonly string? _podman;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The connection.</param>
    /// <param name="home">
    /// The absolute home directory of the account, with <c>.ssh/known_hosts</c> and an identity file that starts with <c>~/</c>. On Linux no
    /// part of its path may be a symbolic link.
    /// </param>
    /// <param name="podman">The absolute path of Podman, or <see langword="null"/> when it was not found, which blocks the step.</param>
    /// <param name="runner">Runs Podman. Give it a time limit.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid, or <paramref name="home"/> is not absolute.</exception>
    public EngineClientStep(EngineClientDeclaration declaration, string home, string? podman, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _home = HomeDescent.Normalize(home);
        _identity = declaration.IdentityBelow(_home);
        _podman = podman;
        _runner = runner;
    }

    /// <inheritdoc />
    public string Name => "engine-client";

    /// <summary>Gets whether the process has administrator rights, which only a test changes.</summary>
    internal bool IsElevated { get; init; } = Environment.IsPrivilegedProcess;

    /// <summary>
    /// Gets the directory with <c>etc/ssh/ssh_config</c>. Podman reads that path on Windows too, on the present drive. Only a test has a
    /// reason to change it.
    /// </summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        // WHY: Every program of the account can add a directory to PATH, and its podman must not get administrator rights.
        if (IsElevated)
        {
            throw new InvalidOperationException("podman comes from PATH, so this command does not run with administrator rights. Use an ordinary terminal.");
        }

        await RequirePin(cancellationToken).ConfigureAwait(false);
        List<PlannedChange> changes = [];
        var connections = await Connections(cancellationToken).ConfigureAwait(false);
        var installed = Named(connections);
        if (Difference(installed) is { } difference)
        {
            changes.Add(StepGuard.Change(difference, ChangePrivilege.Unprivileged, async stop => await Store(installed, stop).ConfigureAwait(false)));
        }

        if (_declaration.MakeDefault && installed is not { IsDefault: true })
        {
            var former = connections.FirstOrDefault(static connection => connection.IsDefault);
            changes.Add(StepGuard.Change(
                $"make {_declaration.Connection} the default Podman connection{(former is null ? string.Empty : $" instead of {former.Name}")}", ChangePrivilege.Unprivileged, MakeDefault));
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    /// <summary>Describes the change that the connection needs, or returns <see langword="null"/>.</summary>
    /// <exception cref="InvalidOperationException">The connection does not belong to the configuration of the account.</exception>
    private string? Difference(EngineConnection? installed) => installed switch
    {
        null => $"add the Podman connection {_declaration.Connection} to {_declaration.Address}",
        { IsMachine: true } or { IsWritable: false } => throw new InvalidOperationException(
            $"The Podman connection {_declaration.Connection} belongs to a Podman machine or to a file that Podman does not change. Choose another name."),
        _ when installed.Uri != _declaration.Address =>
            $"replace the Podman connection {_declaration.Connection}: {installed.ShownUri} becomes {_declaration.Address}",
        _ when installed.Identity != _identity => $"replace the Podman connection {_declaration.Connection} to {_declaration.Address}, which names another identity file",
        _ => null,
    };

    private async Task Store(EngineConnection? planned, CancellationToken cancellationToken)
    {
        if (Named(await Connections(cancellationToken).ConfigureAwait(false)) != planned)
        {
            throw new InvalidOperationException($"The Podman connection {_declaration.Connection} changed after it was read, and was kept. Run the command again.");
        }

        await RequirePin(cancellationToken).ConfigureAwait(false);
        if (planned is not null)
        {
            _ = await Podman(["remove", _declaration.Connection], cancellationToken).ConfigureAwait(false);
        }

        _ = await Podman(["add", "--identity", _identity, _declaration.Connection, _declaration.Address], cancellationToken).ConfigureAwait(false);
        if (planned is { IsDefault: true })
        {
            // WHY: Podman forgets the default when it removes that connection.
            await MakeDefault(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RequirePin(CancellationToken cancellationToken)
    {
        await PodmanSshConfiguration.RequireSameHost(_home, Path.Join(SystemRoot, "etc/ssh/ssh_config"), _declaration.Host, cancellationToken).ConfigureAwait(false);
        await KnownHosts.RequirePin(_home, _declaration.KnownHostsName, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Selects the connection. Podman ignores <c>--default</c> of a new SSH connection, so this is a command of its own.</summary>
    private async Task MakeDefault(CancellationToken cancellationToken) =>
        _ = await Podman(["default", _declaration.Connection], cancellationToken).ConfigureAwait(false);

    private EngineConnection? Named(EngineConnection[] connections) => connections.FirstOrDefault(connection => connection.Name == _declaration.Connection);

    private async Task<EngineConnection[]> Connections(CancellationToken cancellationToken)
    {
        var output = await Podman(["list", "--format", "json"], cancellationToken).ConfigureAwait(false);
        try
        {
            return [.. (JsonSerializer.Deserialize(output, EngineConnectionJsonContext.Default.EngineConnectionArray) ?? []).OfType<EngineConnection>()];
        }
        catch (JsonException)
        {
            // WHY: The message of the serializer can quote an address, which can have a password.
            throw new InvalidOperationException("podman system connection list printed no list of connections that can be read.");
        }
    }

    private async Task<string> Podman(string[] arguments, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(_podman ?? throw new InvalidOperationException("podman was not found on PATH."), ["system", "connection", .. arguments]);
        ProcessEnvironment.Remove(startInfo, ["CONTAINER_HOST", "CONTAINER_CONNECTION"]);
        startInfo.StandardOutputEncoding = Encoding.UTF8;
        return await HostProgram.Output(_runner, startInfo, $"podman system connection {arguments[0]}", cancellationToken).ConfigureAwait(false);
    }
}
