using System.Net;
using System.Net.NetworkInformation;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Creates the declared Hyper-V firewall rules for a registered WSL distribution, limited to the peers in the declared ranges and, with an
/// address command, to the current addresses of the host in these ranges. A rule with the declared display name gets the declared scope. The
/// step takes over another rule only when it is the declared one without a scope, removes no rule, and stops before the first change when a
/// rule conflicts or an address cannot be confirmed. It runs on Windows.
/// </summary>
public sealed class HyperVFirewallStep : IConvergenceStep
{
    private readonly HyperVFirewallDeclaration _declaration;
    private readonly HyperVRuleComparison _comparison;
    private readonly string _distribution;
    private readonly IProcessRunner _runner;
    private readonly IHyperVFirewall _firewall;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The rules.</param>
    /// <param name="distribution">The name of the WSL distribution, which must be registered for the account that runs the step.</param>
    /// <param name="runner">Runs <c>wsl.exe</c>, Windows PowerShell, and the address command. An apply needs an elevated process.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> or <paramref name="distribution"/> is invalid.</exception>
    public HyperVFirewallStep(HyperVFirewallDeclaration declaration, string distribution, IProcessRunner runner)
        : this(declaration, distribution, runner, firewall: null)
    {
    }

    /// <summary>Creates the step with another firewall, for a test.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> or <paramref name="distribution"/> is invalid.</exception>
    internal HyperVFirewallStep(HyperVFirewallDeclaration declaration, string distribution, IProcessRunner runner, IHyperVFirewall? firewall)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(DeclarationRules.IsText(distribution) ? null : "The distribution must be visible text.", nameof(distribution));
        _declaration = declaration;
        _comparison = new HyperVRuleComparison(declaration);
        _distribution = distribution;
        _runner = runner;
        _firewall = firewall ?? new NetSecurityFirewall(declaration, runner);
    }

    /// <summary>Gets what returns the addresses of the network interfaces that are up, which only a test changes.</summary>
    public Func<IReadOnlyCollection<IPAddress>> AssignedAddresses { get; init; } = ReadAssignedAddresses;

    /// <inheritdoc />
    public string Name => "hyperv-firewall";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        var addresses = await Addresses(cancellationToken).ConfigureAwait(false);
        var pending = await Pending(addresses, cancellationToken).ConfigureAwait(false);
        return StepGuard.Planned(
        [
            .. pending.Select(change => StepGuard.Change(
                Description(change.Rule, change.Current, addresses),
                ChangePrivilege.Elevated,
                async token => await Apply(change.Rule, addresses, token).ConfigureAwait(false))),
        ]);
    }).ConfigureAwait(false);

    private string Description(HyperVFirewallRule rule, StoredHyperVRule? current, string[] addresses)
    {
        var target = $"the rule {rule.Name} for {rule.Protocol} {rule.Port} at {Scope(addresses, _declaration.RemoteAddresses)}";
        if (current is null)
        {
            return $"create {target}";
        }

        var name = current.DisplayName == rule.DisplayName ? string.Empty : $", named {current.DisplayName}";
        return $"change {target}; now it is at {Scope(current.LocalAddresses, current.RemoteAddresses)}{name}";
    }

    private static string Scope(IReadOnlyCollection<string> local, IReadOnlyCollection<string> remote) => $"{Join(local)} from {Join(remote)}";

    private static string Join(IReadOnlyCollection<string> addresses) =>
        addresses.Count == 0 ? HyperVRuleComparison.AnyAddress : string.Join(", ", addresses);

    private async Task Apply(HyperVFirewallRule rule, string[] addresses, CancellationToken cancellationToken)
    {
        // WHY: The rules and the addresses can change between the plan and this write, and a stale scope would open another address.
        var current = await Pending(addresses, cancellationToken).ConfigureAwait(false);
        var index = current.FindIndex(change => ReferenceEquals(change.Rule, rule));
        if (index < 0)
        {
            return;
        }

        var refreshed = await Addresses(cancellationToken).ConfigureAwait(false);
        if (!addresses.SequenceEqual(refreshed, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The addresses of the host changed. Plan again before an apply.");
        }

        await _firewall.Write(rule, addresses, create: current[index].Current is null, cancellationToken).ConfigureAwait(false);
    }

    private async Task<List<(HyperVFirewallRule Rule, StoredHyperVRule? Current)>> Pending(string[] addresses, CancellationToken cancellationToken)
    {
        var persistent = await _firewall.Read("PersistentStore", cancellationToken).ConfigureAwait(false);
        var active = await _firewall.Read("ActiveStore", cancellationToken).ConfigureAwait(false);
        return _comparison.Pending(persistent, active, addresses);
    }

    private async Task<string[]> Addresses(CancellationToken cancellationToken)
    {
        _ = await WslDistributions.Require(_runner, _distribution, cancellationToken).ConfigureAwait(false);
        if (_declaration.LocalAddressCommand.Count == 0)
        {
            return [HyperVRuleComparison.AnyAddress];
        }

        var command = HostProgram.StartInfo(_declaration.LocalAddressCommand[0], [.. _declaration.LocalAddressCommand.Skip(1)]);
        var reported = HostProgram.Lines(await HostProgram.Output(_runner, command, "The local address command", cancellationToken).ConfigureAwait(false));
        return Confirmed(reported);
    }

    /// <summary>Returns the reported addresses in a fixed order.</summary>
    /// <exception cref="InvalidOperationException">No address is reported, or one is outside the ranges or not assigned to this host.</exception>
    private string[] Confirmed(string[] reported)
    {
        var assigned = AssignedAddresses().ToHashSet();
        HashSet<IPAddress> addresses = [];
        foreach (var value in reported)
        {
            if (!IPAddress.TryParse(value, out var address) || !_declaration.Contains(address) || !assigned.Contains(address))
            {
                throw new InvalidOperationException(
                    "The local address command must print only addresses in the declared ranges that an active network interface of this host has.");
            }

            addresses.Add(address);
        }

        return addresses.Count == 0
            ? throw new InvalidOperationException("The local address command printed no address.")
            : [.. addresses.Select(static address => address.ToString()).Order(StringComparer.Ordinal)];
    }

    private static IPAddress[] ReadAssignedAddresses() =>
    [
        .. NetworkInterface.GetAllNetworkInterfaces()
            .Where(static network => network.OperationalStatus == OperationalStatus.Up)
            .SelectMany(static network => network.GetIPProperties().UnicastAddresses)
            .Select(static unicast => unicast.Address),
    ];
}
