using System.Globalization;
using System.Text;
using System.Text.Json;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Makes the declared engine the default of a Windows account: a Podman connection with TLS on both sides, and the variables that Docker
/// clients read. It needs an installed <see cref="EngineIdentity"/>. It stops before the first change when a connection, a variable, or
/// the terminal selects another engine, and removes nothing. <c>DOCKER_HOST</c> is set last. It needs no elevation.
/// </summary>
public sealed class EngineClientStep : IConvergenceStep
{
    private const string DockerHost = "DOCKER_HOST";
    private const string CertificatePath = "DOCKER_CERT_PATH";
    private const string Verify = "DOCKER_TLS_VERIFY";
    private const string PrivilegedRyuk = "TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED";
    private const string PodmanConnection = "CONTAINER_CONNECTION";
    private const string TestcontainersHost = "TESTCONTAINERS_HOST_OVERRIDE";

    /// <summary>The variables that select another engine than <c>DOCKER_HOST</c> or the default connection.</summary>
    private static readonly string[] Selections = ["DOCKER_CONTEXT", "CONTAINER_HOST", PodmanConnection, TestcontainersHost];

    /// <summary>The variables that make Podman read or write another list of connections.</summary>
    private static readonly string[] Locations = ["PODMAN_CONNECTIONS_CONF", "CONTAINERS_CONF", "CONTAINERS_CONF_OVERRIDE", "XDG_CONFIG_HOME"];

    private readonly EngineDeclaration _declaration;
    private readonly EngineIdentityStore _store;
    private readonly string? _podman;
    private readonly IEngineClientEnvironment _environment;
    private readonly IProcessRunner _runner;
    private readonly (string Name, string Value)[] _variables;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The engine.</param>
    /// <param name="localData">The local application data directory of the account, which has the identity.</param>
    /// <param name="podman">The absolute path of <c>podman.exe</c>, or <see langword="null"/> when it was not found, which blocks the step.</param>
    /// <param name="environment">The variables of the account.</param>
    /// <param name="runner">Runs <c>wsl.exe</c> and <c>podman.exe</c>. Give it a time limit.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="localData"/> is not an absolute path, or the system is neither Linux nor Windows.</exception>
    public EngineClientStep(EngineDeclaration declaration, string localData, string? podman, IEngineClientEnvironment environment, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(localData);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _store = new EngineIdentityStore(EngineRole.Client, localData);
        _podman = podman;
        _environment = environment;
        _runner = runner;
        _variables = Variables(declaration, _store.Active);
    }

    /// <inheritdoc />
    public string Name => "engine";

    /// <summary>Gets whether the process has administrator rights, which only a test changes.</summary>
    internal bool IsElevated { get; init; } = Environment.IsPrivilegedProcess;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        using var lease = _store.Acquire(create: false);
        await Check(cancellationToken).ConfigureAwait(false);
        List<PlannedChange> changes = [];
        var variables = _variables.Where(NeedsChange).ToArray();
        if (await ConnectionNeedsChange(cancellationToken).ConfigureAwait(false))
        {
            changes.Add(StepGuard.Change(
                $"make {_declaration.Connection} at {_declaration.Endpoint} with mutual TLS the default Podman connection", ChangePrivilege.Unprivileged, AddConnection));
        }

        changes.AddRange(variables.Select(variable => StepGuard.Change(
            $"set {variable.Name} to {variable.Value} for the account", ChangePrivilege.Unprivileged, async token => await SetVariable(variable, token).ConfigureAwait(false))));
        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    private static (string Name, string Value)[] Variables(EngineDeclaration declaration, string directory)
    {
        List<(string Name, string Value)> variables = [(CertificatePath, directory), (Verify, "1")];
        if (declaration.TestcontainersUserId is { } user)
        {
            variables.Add(("TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE", string.Create(CultureInfo.InvariantCulture, $"/run/user/{user}/podman/podman.sock")));
            variables.Add((PrivilegedRyuk, "true"));
        }

        // WHY: The address is last, so a run that stops early leaves no Docker client with the address and without its certificate.
        variables.Add((DockerHost, declaration.Endpoint));
        return [.. variables];
    }

    /// <summary>Checks everything that must hold before a change.</summary>
    private async Task Check(CancellationToken cancellationToken)
    {
        // WHY: Every program of the account can add a directory to PATH, and its podman.exe must not get administrator rights.
        if (IsElevated)
        {
            throw new InvalidOperationException("podman.exe comes from PATH, so this command does not run with administrator rights. Use an ordinary terminal.");
        }

        foreach (var name in Locations.Concat(Selections))
        {
            if (!string.Equals(_environment.Session(name) ?? string.Empty, _environment.Persistent(name) ?? string.Empty, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{name} differs between this terminal and the account. Open a new terminal without your own value.");
            }
        }

        foreach (var name in Selections)
        {
            var value = _environment.Persistent(name);
            var isOurs = (name == PodmanConnection && value == _declaration.Connection) || (name == TestcontainersHost && value == "127.0.0.1");
            if (!string.IsNullOrEmpty(value) && !isOurs)
            {
                throw new InvalidOperationException($"{name} selects another engine. Remove it first.");
            }
        }

        await WslDistributions.Require(_runner, _declaration.Distribution, cancellationToken).ConfigureAwait(false);
        if (_store.Read(_declaration.ClientName) is null)
        {
            throw new InvalidOperationException($"{_store.Active} has no client identity. Install one with workstation engine identity apply.");
        }
    }

    private bool NeedsChange((string Name, string Value) variable)
    {
        var (name, desired) = variable;
        var value = _environment.Persistent(name);
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        var isDesired = string.Equals(value, desired, name == CertificatePath ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            || (name is Verify or PrivilegedRyuk && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase));
        return isDesired ? false : throw new InvalidOperationException($"{name} already has another value for the account. Remove it first.");
    }

    /// <summary>Reports whether the connection is to be added or made the default.</summary>
    /// <exception cref="InvalidOperationException">Another connection is the default or has the name.</exception>
    private async Task<bool> ConnectionNeedsChange(CancellationToken cancellationToken)
    {
        var connections = await Connections(cancellationToken).ConfigureAwait(false);
        var named = connections.Where(connection => string.Equals(connection.Name, _declaration.Connection, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (connections.Except(named).Any(static connection => connection.IsDefault))
        {
            throw new InvalidOperationException("Another Podman connection is the default. Change the default yourself first.");
        }

        return named switch
        {
            [] => true,
            [var connection] when IsDeclared(connection) => !connection.IsDefault,
            _ => throw new InvalidOperationException($"The Podman connection {_declaration.Connection} exists with another address, certificate, or owner. Remove it first."),
        };
    }

    private bool IsDeclared(EngineConnection connection)
    {
        var names = EngineIdentity.Names(EngineRole.Client);
        return connection.Name == _declaration.Connection
            && connection.IsWritable
            && !connection.IsMachine
            && string.IsNullOrEmpty(connection.Identity)
            && connection.Uri == _declaration.Endpoint
            && IsFile(connection.Ca, names.Ca)
            && IsFile(connection.Certificate, names.Certificate)
            && IsFile(connection.PrivateKey, names.PrivateKey);
    }

    private bool IsFile(string? path, string name) => string.Equals(path, Path.Join(_store.Active, name), StringComparison.OrdinalIgnoreCase);

    private async Task<EngineConnection[]> Connections(CancellationToken cancellationToken)
    {
        var output = await Podman(["system", "connection", "list", "--format", "json"], "podman system connection list", cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize(output, EngineConnectionJsonContext.Default.EngineConnectionArray) ?? [];
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("podman system connection list printed no list of connections that can be read.");
        }
    }

    private async Task AddConnection(CancellationToken cancellationToken)
    {
        using var lease = _store.Acquire(create: true);
        await Check(cancellationToken).ConfigureAwait(false);
        if (await ConnectionNeedsChange(cancellationToken).ConfigureAwait(false))
        {
            var names = EngineIdentity.Names(EngineRole.Client);
            await Podman(
                [
                    "system", "connection", "add", "--default", _declaration.Connection,
                    "--tls-ca", Path.Join(_store.Active, names.Ca), "--tls-cert", Path.Join(_store.Active, names.Certificate), "--tls-key", Path.Join(_store.Active, names.PrivateKey),
                    _declaration.Endpoint,
                ],
                "podman system connection add",
                cancellationToken).ConfigureAwait(false);
        }

        await RequireConnection(cancellationToken).ConfigureAwait(false);
    }

    private async Task SetVariable((string Name, string Value) variable, CancellationToken cancellationToken)
    {
        using var lease = _store.Acquire(create: true);
        await Check(cancellationToken).ConfigureAwait(false);
        await RequireConnection(cancellationToken).ConfigureAwait(false);
        if (variable.Name == DockerHost && _variables[..^1].Any(NeedsChange))
        {
            throw new InvalidOperationException($"{DockerHost} is not set while another variable of the engine is missing.");
        }

        if (!NeedsChange(variable))
        {
            return;
        }

        _environment.SetPersistent(variable.Name, variable.Value);
        if (NeedsChange(variable))
        {
            throw new InvalidOperationException($"{variable.Name} did not keep its value.");
        }
    }

    private async Task RequireConnection(CancellationToken cancellationToken)
    {
        if (await ConnectionNeedsChange(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"Podman has no default connection {_declaration.Connection}.");
        }
    }

    private async Task<string> Podman(string[] arguments, string action, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(_podman ?? throw new InvalidOperationException("podman.exe was not found on PATH."), arguments);
        startInfo.StandardOutputEncoding = Encoding.UTF8;
        return await HostProgram.Output(_runner, startInfo, action, cancellationToken).ConfigureAwait(false);
    }
}
