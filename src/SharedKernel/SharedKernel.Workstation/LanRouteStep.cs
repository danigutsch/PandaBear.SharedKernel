using System.Text.Json;
using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Keeps the traffic for the local network on the link of the host while an overlay network has a route for the same prefix. It adds one routing
/// rule to the active NetworkManager connection of that link, and never changes or removes another rule.
/// </summary>
public sealed class LanRouteStep : IConvergenceStep
{
    private readonly LanRouteDeclaration _declaration;
    private readonly string _home;
    private readonly IProcessRunner _runner;
    private readonly IProcessRunner _privileged;
    private readonly List<string> _notes = [];

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">
    /// Where the prefix is, and the overlay network. From a file it must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on it.
    /// </param>
    /// <param name="home">The absolute home directory. On Linux no part of its path may be a symbolic link.</param>
    /// <param name="runner">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs the changes of an apply with administrator rights: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid, or <paramref name="home"/> is not absolute.</exception>
    public LanRouteStep(LanRouteDeclaration declaration, string home, IProcessRunner runner, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _home = HomeDescent.Normalize(home);
        _runner = runner;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the programs of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <summary>Gets why the last observation found that the rule cannot be set on this host now, although nothing is wrong.</summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <inheritdoc />
    public string Name => "lan-route";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        var (connection, isSaved, isActive) = await Find(cancellationToken).ConfigureAwait(false);
        return connection is null || (isSaved && isActive)
            ? StepObservation.Satisfied()
            : StepObservation.Changes([StepGuard.Change(
                $"keep the local network on the link of {connection.Device} with a routing rule of the priority {_declaration.Priority}",
                ChangePrivilege.Elevated,
                async stop => await Apply(connection, stop).ConfigureAwait(false))]);
    }).ConfigureAwait(false);

    /// <summary>Stores the rule and puts it into the kernel, then checks that both have it.</summary>
    private async Task Apply(LanConnection connection, CancellationToken cancellationToken)
    {
        // WHY: Another run, another program, or a new network can change the host after the plan.
        var before = await Find(cancellationToken).ConfigureAwait(false);
        if (before.Connection?.Profile != connection.Profile || before.Connection?.Device != connection.Device)
        {
            throw new InvalidOperationException("The network changed meanwhile, and nothing was changed. Run the command again.");
        }

        if (before is { IsSaved: true, IsActive: true })
        {
            return;
        }

        if (!before.IsSaved)
        {
            await connection.Save(_privileged, cancellationToken).ConfigureAwait(false);
        }

        await connection.Reapply(_privileged, cancellationToken).ConfigureAwait(false);

        // WHY: A host that left the local network meanwhile needs no change, which would hide that the rule was not checked.
        var after = await Find(cancellationToken).ConfigureAwait(false);
        if (after is not { IsSaved: true, IsActive: true } || after.Connection?.Profile != connection.Profile)
        {
            throw new InvalidOperationException("NetworkManager did not keep the rule, or the network changed meanwhile. Run the command again.");
        }
    }

    /// <summary>Returns the connection that needs the rule, or <see langword="null"/> when the local traffic of the host does not need it or nothing can set it.</summary>
    private async Task<(LanConnection? Connection, bool IsSaved, bool IsActive)> Find(CancellationToken cancellationToken)
    {
        _notes.Clear();
        if (await Prefix(cancellationToken).ConfigureAwait(false) is not { } prefix)
        {
            return default;
        }

        if (!Exists(LanRoutes.Program))
        {
            throw new InvalidOperationException($"{LanRoutes.Program} does not exist, so the routes of the host cannot be read.");
        }

        LanRoutes routes = new(_declaration, prefix, _runner);
        var rules = await routes.Rules(cancellationToken).ConfigureAwait(false);
        if (await Connection(prefix, routes, rules, cancellationToken).ConfigureAwait(false) is not { } connection)
        {
            // WHY: The rule without its limit is a risk exactly on the networks where this host needs no rule.
            routes.RefuseUnlimited(rules);
            return default;
        }

        return (connection, await connection.IsSaved(_runner, cancellationToken).ConfigureAwait(false), routes.IsActive(rules));
    }

    /// <summary>Returns the connection of the link to the local network, or <see langword="null"/> when the overlay network does not take its traffic or there is none.</summary>
    private async Task<LanConnection?> Connection(LanPrefix prefix, LanRoutes routes, JsonElement[] rules, CancellationToken cancellationToken)
    {
        if (!await routes.IsTakenByOverlay(rules, cancellationToken).ConfigureAwait(false)
            || await routes.Link(cancellationToken).ConfigureAwait(false) is not { } device)
        {
            return null;
        }

        if (!Exists(LanConnection.Program))
        {
            _notes.Add($"{LanConnection.Program} does not exist, so nothing keeps the local network on the link of {device}.");
            return null;
        }

        return await LanConnection.Find(_declaration, prefix, device, _runner, _notes.Add, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the prefix from its private file, or returns <see langword="null"/> when this host has none.</summary>
    /// <exception cref="InvalidOperationException">The file is not private to the account, or holds something else.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    private async Task<LanPrefix?> Prefix(CancellationToken cancellationToken)
    {
        var file = _declaration.PrefixFile;
        var installed = await HomeWrite.Observe(new HomeDescent(_home, RepositoryPath.Parse(file), AllowsGroupWrite: false), cancellationToken).ConfigureAwait(false);
        if (installed is null)
        {
            _notes.Add($"{file} does not exist, so this host has no local network to keep on its link.");
            return null;
        }

        return installed.Mode is null or HomeFileModes.OwnerOnly
            ? LanPrefix.Parse(installed.Content.Span, file)
            : throw new InvalidOperationException($"{file} must have the permissions 0600.");
    }

    private bool Exists(string program) => File.Exists(Path.Join(SystemRoot, program));
}
