using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Stops declared libvirt networks and turns their autostart off, and keeps their definitions. It changes a network only while libvirt has
/// no guest at all, running or not, because a guest could need the network. A host without libvirt needs no change.
/// </summary>
public sealed class LibvirtNetworksStep : IConvergenceStep
{
    private static readonly string[] InstallationMarkers =
        ["usr/sbin/libvirtd", "usr/sbin/virtnetworkd", "run/libvirt/libvirt-sock", "run/libvirt/virtnetworkd-sock"];

    private readonly LibvirtNetworksDeclaration _declaration;
    private readonly LibvirtClient _client;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">
    /// The connection and the networks. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.
    /// </param>
    /// <param name="privileged">
    /// Runs <c>virsh</c>. An apply needs administrator rights, also to read, because the access rules of libvirt can hide a guest from an
    /// account: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends. A preview can run as the account.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public LibvirtNetworksStep(LibvirtNetworksDeclaration declaration, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _client = new LibvirtClient(declaration.Connection, privileged);
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "libvirt-network";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        if (!File.Exists(Path.Join(SystemRoot, LibvirtClient.Program)))
        {
            return IsInstalled()
                ? StepObservation.Blocked($"libvirt is installed, but its client {LibvirtClient.Program} is not, so its networks cannot be read.")
                : StepObservation.Satisfied();
        }

        var known = await _client.Query(cancellationToken, "net-list", "--all", "--name").ConfigureAwait(false);
        List<PlannedChange> changes = [];
        foreach (var name in _declaration.Stopped.Where(name => known.Contains(name, StringComparer.Ordinal)))
        {
            changes.AddRange(await Plan(name, cancellationToken).ConfigureAwait(false));
        }

        if (changes.Count > 0)
        {
            await RequireNoGuests(cancellationToken).ConfigureAwait(false);
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    private bool IsInstalled() =>
        InstallationMarkers.Concat(_declaration.Stopped.Select(static name => $"etc/libvirt/qemu/networks/{name}.xml"))
            .Any(marker => File.Exists(Path.Join(SystemRoot, marker)));

    private async Task<List<PlannedChange>> Plan(string name, CancellationToken cancellationToken)
    {
        var id = await Id(name, cancellationToken).ConfigureAwait(false);
        var active = await Lists(id, cancellationToken).ConfigureAwait(false);
        var autostart = await Lists(id, cancellationToken, "--all", "--autostart").ConfigureAwait(false);
        List<PlannedChange> changes = [];
        if (active || autostart)
        {
            await RequirePersistent(name, id, cancellationToken).ConfigureAwait(false);
        }

        if (autostart)
        {
            changes.Add(StepGuard.Change($"turn the autostart of the network {name} off", ChangePrivilege.Elevated, async token =>
            {
                await _client.Change(token, "net-autostart", id, "--disable").ConfigureAwait(false);
                await RequirePersistent(name, id, token).ConfigureAwait(false);
            }));
        }

        if (active)
        {
            changes.Add(StepGuard.Change($"stop the network {name}", ChangePrivilege.Elevated, async token =>
            {
                await RequireNoGuests(token).ConfigureAwait(false);
                await _client.Change(token, "net-destroy", id).ConfigureAwait(false);
                await RequirePersistent(name, id, token).ConfigureAwait(false);
            }));
        }

        return changes;
    }

    private async Task<string> Id(string name, CancellationToken cancellationToken) =>
        await _client.Query(cancellationToken, "net-uuid", name).ConfigureAwait(false) is [var id] && Guid.TryParseExact(id, "D", out _)
            ? id
            : throw new InvalidOperationException($"virsh printed no UUID for the network {name}.");

    private async Task<bool> Lists(string id, CancellationToken cancellationToken, params string[] filters)
    {
        var listed = await _client.Query(cancellationToken, ["net-list", .. filters, "--uuid"]).ConfigureAwait(false);
        return listed.Contains(id, StringComparer.Ordinal);
    }

    private async Task RequirePersistent(string name, string id, CancellationToken cancellationToken)
    {
        var current = await Id(name, cancellationToken).ConfigureAwait(false);
        if (current != id || !await Lists(id, cancellationToken, "--all", "--persistent").ConfigureAwait(false))
        {
            throw new InvalidOperationException($"The network {name} has no persistent definition, so stopping it would remove it.");
        }
    }

    private async Task RequireNoGuests(CancellationToken cancellationToken)
    {
        var guests = await _client.Query(cancellationToken, "list", "--all", "--uuid").ConfigureAwait(false);
        if (guests.Length > 0)
        {
            throw new InvalidOperationException("libvirt has guests, which could need the networks. Review them before a network is stopped.");
        }
    }
}
