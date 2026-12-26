using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Offers the rootless Podman of the account at its private socket, which a client reaches through SSH: it enables the unit
/// <c>podman.socket</c> that Podman ships, and turns off the units that the declaration forbids. It installs no unit, and refuses a socket
/// unit that listens anywhere else, such as on the network. It runs on Linux without elevation.
/// </summary>
public sealed class EngineServerStep : IConvergenceStep
{
    private const string Socket = "podman.socket";

    private readonly EngineServerDeclaration _declaration;
    private readonly string? _runtimeDirectory;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The engine.</param>
    /// <param name="runtimeDirectory">The runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), or <see langword="null"/>, which blocks the step.</param>
    /// <param name="runner">Runs <c>systemctl --user</c>. Give it a time limit.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public EngineServerStep(EngineServerDeclaration declaration, string? runtimeDirectory, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _runtimeDirectory = runtimeDirectory;
        _runner = runner;
    }

    /// <inheritdoc />
    public string Name => "engine-server";

    /// <summary>Gets whether the process runs as root, which only a test changes.</summary>
    internal bool IsRoot { get; init; } = Environment.IsPrivilegedProcess;

    /// <summary>Gets what returns whether a path is a socket, or <see langword="null"/> when nothing has the name. Only a test changes it.</summary>
    internal Func<string, bool?> IsSocket { get; init; } = static path =>
        OperatingSystem.IsWindows() || InstalledFile.Status(path) is not { } status ? null : status.Type == UnixFileType.Socket;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        if (IsRoot)
        {
            throw new InvalidOperationException("The engine is served by an ordinary account, not by root.");
        }

        List<PlannedChange> changes = [];

        // WHY: A socket that is still active would start its service again.
        foreach (var unit in _declaration.ForbiddenUnits.OrderBy(static unit => unit.EndsWith(".service", StringComparison.Ordinal)))
        {
            var status = await Status(unit, cancellationToken).ConfigureAwait(false);
            await RequireNoOtherTrigger(unit, status, cancellationToken).ConfigureAwait(false);
            if (!status.IsOff)
            {
                changes.Add(StepGuard.Change($"stop and disable {unit}", ChangePrivilege.Unprivileged, async stop => await TurnOff(unit, stop).ConfigureAwait(false)));
            }
        }

        if (!await IsServed(cancellationToken).ConfigureAwait(false))
        {
            changes.Add(StepGuard.Change($"offer the engine at {SocketPath()} with {Socket}", ChangePrivilege.Unprivileged, Serve));
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    /// <summary>Checks that no unit outside the declaration can start a forbidden one. It is not turned off, because the declaration does not name it.</summary>
    private async Task RequireNoOtherTrigger(string unit, EngineUnitStatus status, CancellationToken cancellationToken)
    {
        foreach (var trigger in status.Triggers.Except(_declaration.ForbiddenUnits, StringComparer.Ordinal))
        {
            var other = await Status(trigger, cancellationToken).ConfigureAwait(false);
            if (!other.IsOff)
            {
                throw new InvalidOperationException($"{trigger} can start {unit}. Add {trigger} to forbiddenUnits, or change it by hand.");
            }
        }
    }

    private async Task TurnOff(string unit, CancellationToken cancellationToken)
    {
        await Command(["disable", "--now", unit], cancellationToken).ConfigureAwait(false);
        var status = await Status(unit, cancellationToken).ConfigureAwait(false);
        if (!status.IsOff)
        {
            throw new InvalidOperationException($"{unit} is still active or enabled. Check which unit starts it.");
        }
    }

    private async Task Serve(CancellationToken cancellationToken)
    {
        if (IsSocket(SocketPath()) == false)
        {
            throw new InvalidOperationException($"{SocketPath()} is not a socket. Check it and remove it first.");
        }

        // WHY: A unit that is active although its socket was removed listens again only after a restart.
        var status = await Status(Socket, cancellationToken).ConfigureAwait(false);
        await Command(status.IsRunning ? ["restart", Socket] : ["enable", "--now", Socket], cancellationToken).ConfigureAwait(false);
        if (!await IsServed(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"{Socket} did not stay active. See journalctl --user --unit {Socket}.");
        }
    }

    /// <summary>Reports whether the socket unit of Podman runs and its socket exists.</summary>
    /// <exception cref="InvalidOperationException">Podman is not installed, or its socket unit listens elsewhere.</exception>
    private async Task<bool> IsServed(CancellationToken cancellationToken)
    {
        var path = SocketPath();
        var socket = await Status(Socket, cancellationToken).ConfigureAwait(false);
        return socket["LoadState"] != "loaded" ? throw new InvalidOperationException($"The user manager has no {Socket}. Install Podman first.")
            : socket["Listen"] != path + " (Stream)" ? throw new InvalidOperationException($"{Socket} must listen only at {path}.")
            : socket.IsRunning && IsSocket(path) == true;
    }

    private string SocketPath() => _runtimeDirectory is { } directory && Path.IsPathFullyQualified(directory)
        ? Path.Join(directory, "podman", "podman.sock")
        : throw new InvalidOperationException("XDG_RUNTIME_DIR is not set, so the account has no systemd user manager.");

    private async Task<EngineUnitStatus> Status(string unit, CancellationToken cancellationToken) =>
        await EngineUnitStatus.Read(_runner, unit, cancellationToken).ConfigureAwait(false);

    private async Task Command(string[] arguments, CancellationToken cancellationToken) => await HostProgram.Output(
        _runner, HostProgram.StartInfo("/usr/bin/systemctl", ["--user", .. arguments]), $"systemctl --user {string.Join(' ', arguments)}", cancellationToken).ConfigureAwait(false);
}
