using System.Text;
using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Offers the rootless Podman of the account at the loopback address with TLS on both sides: it enables <c>podman.socket</c> and a systemd
/// user unit that <c>socat</c> serves. It needs an installed <see cref="EngineIdentity"/>, never opens a port without TLS, never replaces
/// a unit that someone changed, and starts the unit again after a new identity. It runs on Linux without elevation.
/// </summary>
public sealed class EngineServerStep : IConvergenceStep
{
    private const string Socket = "podman.socket";

    private readonly EngineDeclaration _declaration;
    private readonly string _home;
    private readonly string? _runtimeDirectory;
    private readonly IProcessRunner _runner;
    private readonly string _unit;
    private readonly string _unitPath;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The engine.</param>
    /// <param name="home">The home directory of the account.</param>
    /// <param name="runtimeDirectory">The runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), or <see langword="null"/>, which blocks the step.</param>
    /// <param name="runner">Runs <c>systemctl --user</c>. Give it a time limit.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public EngineServerStep(EngineDeclaration declaration, string home, string? runtimeDirectory, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _home = home;
        _runtimeDirectory = runtimeDirectory;
        _runner = runner;
        _unit = EngineUnit.Text(declaration);
        _unitPath = Path.Join(home, ".config", "systemd", "user", EngineUnit.Name);
    }

    /// <inheritdoc />
    public string Name => "engine";

    /// <summary>Gets whether the process runs as root, which only a test changes.</summary>
    internal bool IsRoot { get; init; } = Environment.IsPrivilegedProcess;

    /// <summary>Gets what returns whether a path is a socket, or <see langword="null"/> when nothing has the name. Only a test changes it.</summary>
    internal Func<string, bool?> IsSocket { get; init; } = static path =>
        OperatingSystem.IsWindows() || InstalledFile.Status(path) is not { } status ? null : status.Type == UnixFileType.Socket;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        EngineIdentityStore store = new(EngineRole.Server, _home);
        using var lease = store.Acquire(create: false);
        var state = await Read(store, cancellationToken).ConfigureAwait(false);
        return state.IsCurrent
            ? StepObservation.Satisfied()
            : StepObservation.Changes([StepGuard.Change($"serve {Socket} at {_declaration.Endpoint} with mutual TLS", ChangePrivilege.Unprivileged, Apply)]);
    }).ConfigureAwait(false);

    private async Task Apply(CancellationToken cancellationToken)
    {
        // WHY: The checked certificates, the restart, and its record must belong together, so no run may exchange the identity meanwhile.
        EngineIdentityStore store = new(EngineRole.Server, _home);
        using var lease = store.Acquire(create: true);
        var state = await Read(store, cancellationToken).ConfigureAwait(false);
        if (state.InstalledUnit != _unit)
        {
            await WriteUnit(state.InstalledUnit, cancellationToken).ConfigureAwait(false);
        }

        if (state.NeedsRestart)
        {
            await Command(["daemon-reload"], cancellationToken).ConfigureAwait(false);
        }

        await StartSocket(state, cancellationToken).ConfigureAwait(false);
        if (state.NeedsRestart)
        {
            await Command(["enable", EngineUnit.Name], cancellationToken).ConfigureAwait(false);
            await Command(["restart", EngineUnit.Name], cancellationToken).ConfigureAwait(false);
        }

        var service = await EngineUnitStatus.Read(_runner, EngineUnit.Name, cancellationToken).ConfigureAwait(false);
        var socket = await EngineUnitStatus.Read(_runner, Socket, cancellationToken).ConfigureAwait(false);
        if (!service.IsRunning || !socket.IsRunning || IsSocket(SocketPath()) != true)
        {
            throw new InvalidOperationException($"{EngineUnit.Name} or {Socket} did not stay active. See journalctl --user --unit {EngineUnit.Name}.");
        }

        store.WriteReceipt(state.Revision);
    }

    private async Task StartSocket(EngineServerState state, CancellationToken cancellationToken)
    {
        if (!state.IsSocketRunning)
        {
            await Command(["enable", "--now", Socket], cancellationToken).ConfigureAwait(false);
        }
        else if (!state.IsSocketPresent)
        {
            if (IsSocket(SocketPath()) == false)
            {
                throw new InvalidOperationException($"{SocketPath()} is not a socket. Check it and remove it first.");
            }

            await Command(["restart", Socket], cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<EngineServerState> Read(EngineIdentityStore store, CancellationToken cancellationToken)
    {
        if (IsRoot)
        {
            throw new InvalidOperationException("The engine is served by an ordinary account, not by root.");
        }

        var installed = await InstalledUnit(cancellationToken).ConfigureAwait(false);
        if (installed is not null && !EngineUnit.IsWritten(installed))
        {
            throw new InvalidOperationException($"{_unitPath} has changes that this step did not write. Move them to another unit and remove the file first.");
        }

        var service = await EngineUnitStatus.Read(_runner, EngineUnit.Name, cancellationToken).ConfigureAwait(false);
        if (service["DropInPaths"].Length > 0 || (service["FragmentPath"] is { Length: > 0 } fragment && fragment != _unitPath))
        {
            throw new InvalidOperationException($"{EngineUnit.Name} has settings outside {_unitPath}. Remove them first.");
        }

        var socket = await EngineUnitStatus.Read(_runner, Socket, cancellationToken).ConfigureAwait(false);
        if (socket["LoadState"] != "loaded")
        {
            throw new InvalidOperationException($"The user manager has no {Socket}. Install Podman first.");
        }

        if (socket["Listen"] != SocketPath() + " (Stream)")
        {
            throw new InvalidOperationException($"{Socket} must listen only at {SocketPath()}.");
        }

        var identity = store.Read(_declaration.ClientName)
            ?? throw new InvalidOperationException($"{store.Active} has no server identity. Install one with workstation engine identity apply.");
        var revision = EngineUnit.Digest(_unit) + "\n" + identity.Fingerprints;
        return new EngineServerState(
            installed,
            revision,
            NeedsRestart: installed != _unit || store.ReadReceipt() != revision || !service.IsRunning || service["NeedDaemonReload"] != "no",
            socket.IsRunning,
            IsSocket(SocketPath()) == true);
    }

    private string SocketPath() => _runtimeDirectory is { } directory && Path.IsPathFullyQualified(directory)
        ? Path.Join(directory, "podman", "podman.sock")
        : throw new InvalidOperationException("XDG_RUNTIME_DIR is not set, so the account has no systemd user manager.");

    private async Task<string?> InstalledUnit(CancellationToken cancellationToken) =>
        await InstalledFile.Read(_unitPath, cancellationToken).ConfigureAwait(false) is { } file ? Encoding.UTF8.GetString(file.Content.Span) : null;

    private async Task WriteUnit(string? replaced, CancellationToken cancellationToken)
    {
        var content = Encoding.UTF8.GetBytes(_unit);
        Directory.CreateDirectory(Path.GetDirectoryName(_unitPath)!);
        if (replaced is null)
        {
            if (!SecureFile.TryCreate(_unitPath, content, cancellationToken))
            {
                throw new IOException($"{_unitPath} appeared during the apply. Plan again.");
            }

            return;
        }

        if (await InstalledUnit(cancellationToken).ConfigureAwait(false) != replaced)
        {
            throw new IOException($"{_unitPath} changed during the apply. Plan again.");
        }

        AtomicFile.Replace(_unitPath, content);
    }

    private async Task Command(string[] arguments, CancellationToken cancellationToken) => await HostProgram.Output(
        _runner, HostProgram.StartInfo("/usr/bin/systemctl", ["--user", .. arguments]), $"systemctl --user {string.Join(' ', arguments)}", cancellationToken).ConfigureAwait(false);
}
