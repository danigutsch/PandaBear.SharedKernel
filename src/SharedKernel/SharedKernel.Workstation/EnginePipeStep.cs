using System.Diagnostics;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Offers the engine of a WSL distribution at a named pipe of the Windows account, through SSH with a key that may only forward. The step creates
/// the key, pins the server, authorizes the key, starts the helper of Podman now and at sign-in, and sets the variables of the account. The helper
/// accepts every server that <c>.ssh/known_hosts</c> does not name, so it starts only after a check of the pin.
/// </summary>
internal sealed class EnginePipeStep : IConvergenceStep
{
    private const string SignInName = "SharedKernel engine pipe";

    private readonly EnginePipeDeclaration _declaration;
    private readonly IEnginePipeHost _host;
    private readonly EnginePipeDistribution _distribution;
    private readonly EnginePipeKey _key;
    private readonly EnginePipePin _pin;
    private readonly EnginePipeVariables _variables;
    private readonly EnginePipeHelper? _helper;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The pipe.</param>
    /// <param name="client">The address, the account, and the identity file that the pipe uses.</param>
    /// <param name="home">The absolute home directory of the Windows account.</param>
    /// <param name="podman">The absolute path of Podman, which has the helper beside it, or <see langword="null"/>, which blocks the step.</param>
    /// <param name="host">The Windows host.</param>
    /// <param name="runner">Runs programs. Give it a time limit.</param>
    /// <param name="sendInput">Runs a program with content on its standard input.</param>
    /// <exception cref="ArgumentException">A declaration or <paramref name="home"/> is invalid.</exception>
    public EnginePipeStep(
        EnginePipeDeclaration declaration,
        EngineClientDeclaration client,
        string home,
        string? podman,
        IEnginePipeHost host,
        IProcessRunner runner,
        Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>> sendInput)
    {
        DeclarationRules.ThrowIfInvalid(client.Problem, nameof(client));
        DeclarationRules.ThrowIfInvalid(declaration.Problem ?? EnginePipeDeclaration.ClientProblem(client), nameof(declaration));
        var root = HomeDescent.Normalize(home);
        var identity = client.IdentityBelow(root);
        _declaration = declaration;
        _host = host;
        _distribution = new EnginePipeDistribution(declaration.Distribution, client.User, runner, sendInput);
        _key = new EnginePipeKey(identity, host, runner);
        _pin = new EnginePipePin(root, client.KnownHostsName, host);
        _variables = new EnginePipeVariables(declaration, client.SocketPath, host);
        _helper = podman is null
            ? null
            : new EnginePipeHelper(
                Path.Join(Path.GetDirectoryName(podman), EnginePipeHelper.FileName), host.StateDirectory, declaration.Name, client.Address, identity);
    }

    /// <inheritdoc />
    public string Name => "engine-pipe";

    /// <summary>Gets whether the process has administrator rights.</summary>
    public required bool IsElevated { get; init; }

    /// <summary>Gets how often a new helper is asked for the engine. It tries to reach the SSH server for about a minute.</summary>
    public int Attempts { get; init; } = 60;

    /// <summary>Gets the time between two questions.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets the clock.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        // WHY: The helper lies beside the podman of PATH, to which every program of the account can add a directory.
        if (IsElevated)
        {
            throw new InvalidOperationException("The helper of the pipe comes from PATH, so this command does not run with administrator rights. Use an ordinary terminal.");
        }

        var helper = RequireHelper();
        await _distribution.Require(cancellationToken).ConfigureAwait(false);
        var owner = await Owner(helper, cancellationToken).ConfigureAwait(false);
        var variables = _variables.Plan();
        var access = await PlanAccess(cancellationToken).ConfigureAwait(false);
        return StepGuard.Planned([.. access, .. await PlanHelper(helper, owner, access.Count > 0, cancellationToken).ConfigureAwait(false), .. variables]);
    }).ConfigureAwait(false);

    private static PlannedChange Change(string description, Func<CancellationToken, Task> apply) => StepGuard.Change(description, ChangePrivilege.Unprivileged, apply);

    private EnginePipeHelper RequireHelper()
    {
        var helper = _helper ?? throw new InvalidOperationException("podman was not found on PATH.");
        if (!File.Exists(helper.Program))
        {
            throw new InvalidOperationException($"{EnginePipeHelper.FileName} is not beside the podman that PATH finds. Install Podman for Windows with its installer.");
        }

        helper.Require();
        return helper;
    }

    /// <summary>Plans the key, the pin, and the line in <c>authorized_keys</c>.</summary>
    private async Task<List<PlannedChange>> PlanAccess(CancellationToken cancellationToken)
    {
        List<PlannedChange> changes = [];
        var key = await _key.Read(cancellationToken).ConfigureAwait(false);
        if (key is null)
        {
            changes.Add(Change("create the SSH key of the pipe", _key.Create));
        }

        var server = await _distribution.ServerKey(cancellationToken).ConfigureAwait(false);
        if (!await _pin.IsPinned(server, cancellationToken).ConfigureAwait(false))
        {
            changes.Add(Change("pin the key of the SSH server in .ssh/known_hosts", async stop => await _pin.Add(server, stop).ConfigureAwait(false)));
        }

        if (key is null || !await _distribution.IsAuthorized(key, cancellationToken).ConfigureAwait(false))
        {
            changes.Add(Change(
                $"authorize the key in the WSL distribution {_declaration.Distribution} for forwarding only",
                async stop => await _distribution.Authorize(await RequireKey(stop).ConfigureAwait(false), stop).ConfigureAwait(false)));
        }

        return changes;
    }

    /// <summary>Plans the running helper and its start at sign-in.</summary>
    private async Task<List<PlannedChange>> PlanHelper(EnginePipeHelper helper, PipeOwner? owner, bool hasNewAccess, CancellationToken cancellationToken)
    {
        List<PlannedChange> changes = [];
        var reason = owner switch
        {
            null => $"start {EnginePipeHelper.FileName}",
            _ when !helper.IsCurrent(owner) => $"restart {EnginePipeHelper.FileName} with the declared settings",
            _ when hasNewAccess => $"restart {EnginePipeHelper.FileName} with the new access",
            _ when !await _host.Answers(_declaration.Name, cancellationToken).ConfigureAwait(false) => $"restart {EnginePipeHelper.FileName}, behind which no engine answers",
            _ => null,
        };
        if (reason is not null)
        {
            changes.Add(Change($"{reason} for the pipe {_declaration.Name}", async stop => await Restart(helper, stop).ConfigureAwait(false)));
        }

        if (_host.SignInCommand(SignInName) != helper.CommandLine)
        {
            changes.Add(Change($"start {EnginePipeHelper.FileName} when the account signs in", _ =>
            {
                _host.SetSignInCommand(SignInName, helper.CommandLine);
                return Task.CompletedTask;
            }));
        }

        return changes;
    }

    private async Task Restart(EnginePipeHelper helper, CancellationToken cancellationToken)
    {
        _ = await RequireKey(cancellationToken).ConfigureAwait(false);
        if (!await _pin.IsPinned(await _distribution.ServerKey(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($".ssh/known_hosts does not name the SSH server, so {EnginePipeHelper.FileName} would accept every server, and was not started.");
        }

        if (await Owner(helper, cancellationToken).ConfigureAwait(false) is { } owner)
        {
            await _host.Stop(owner, cancellationToken).ConfigureAwait(false);
        }

        _host.EnsureDirectory(_host.StateDirectory);
        _host.Start(helper.Program, helper.Arguments);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            if (await _host.Answers(_declaration.Name, cancellationToken).ConfigureAwait(false))
            {
                // WHY: Another program can have taken the name between the check and the start.
                _ = await Owner(helper, cancellationToken).ConfigureAwait(false);
                return;
            }

            await Task.Delay(Interval, Time, cancellationToken).ConfigureAwait(false);
        }

        throw new InvalidOperationException(
            $"No engine answers at the pipe {_declaration.Name}. Check that the SSH server and the Podman socket of the account run in the WSL distribution {_declaration.Distribution}.");
    }

    private async Task<string> RequireKey(CancellationToken cancellationToken) =>
        await _key.Read(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("The SSH key of the pipe does not exist.");

    /// <summary>Returns the own helper that serves the pipe, or <see langword="null"/> when nothing does.</summary>
    /// <exception cref="InvalidOperationException">Another program serves it, and is never stopped.</exception>
    private async Task<PipeOwner?> Owner(EnginePipeHelper helper, CancellationToken cancellationToken)
    {
        var owner = await _host.Owner(_declaration.Name, cancellationToken).ConfigureAwait(false);
        return owner is null || helper.IsOwn(owner)
            ? owner
            : throw new InvalidOperationException(
                $"Another program serves the pipe {_declaration.Name}: {owner.Program ?? "one that Windows does not name"}. It was not stopped. End it, or choose another name.");
    }
}
