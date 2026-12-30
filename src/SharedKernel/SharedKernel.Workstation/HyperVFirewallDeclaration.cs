using System.Globalization;
using System.Net;

namespace SharedKernel.Workstation;

/// <summary>
/// The Hyper-V firewall rules that let peers in declared address ranges reach a WSL distribution, such as those of a private overlay network
/// and of a trusted local network.
/// </summary>
/// <param name="vmCreatorId">The creator of the virtual machines that the rules are for, as <c>Get-NetFirewallHyperVVMCreator</c> prints it.</param>
/// <param name="remoteAddresses">The ranges of the peers in CIDR notation, at least one.</param>
/// <param name="rules">The rules, at least one. Each name is used once, without regard to case.</param>
/// <param name="localAddressCommand">
/// The absolute path of a Windows program and its arguments, which prints the addresses of the host in the declared ranges, one in each line.
/// The rules then hold only for these addresses. Without it, or when it is empty, they hold for every address of the host, which suits a host
/// whose address can change.
/// </param>
/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
public sealed class HyperVFirewallDeclaration(
    Guid vmCreatorId, IReadOnlyList<string> remoteAddresses, IReadOnlyList<HyperVFirewallRule> rules, IReadOnlyList<string>? localAddressCommand = null)
{
    /// <summary>Gets the creator of the virtual machines that the rules are for.</summary>
    public Guid VmCreatorId { get; } = vmCreatorId;

    /// <summary>Gets the ranges of the peers.</summary>
    public IReadOnlyList<string> RemoteAddresses { get; } = remoteAddresses ?? throw new ArgumentNullException(nameof(remoteAddresses));

    /// <summary>Gets the rules.</summary>
    public IReadOnlyList<HyperVFirewallRule> Rules { get; } = rules ?? throw new ArgumentNullException(nameof(rules));

    /// <summary>Gets the program that prints the addresses of the host, and its arguments, or an empty list when the rules hold for every address.</summary>
    public IReadOnlyList<string> LocalAddressCommand { get; } = localAddressCommand ?? [];

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            if (VmCreatorId == Guid.Empty)
            {
                return "vmCreatorId must be the identity of a creator.";
            }

            if (RemoteAddresses.Count == 0)
            {
                return "remoteAddresses must name at least one range.";
            }

            return DeclarationRules.Entries(RemoteAddresses, "remoteAddresses", "a range in CIDR notation", static value => IPNetwork.TryParse(value, out _))
                ?? RulesProblem()
                ?? CommandProblem();
        }
    }

    /// <summary>Reports whether an address is in a declared range.</summary>
    internal bool Contains(IPAddress address) => RemoteAddresses.Any(range => IPNetwork.Parse(range).Contains(address));

    private string? RulesProblem()
    {
        if (Rules.Count == 0)
        {
            return "rules must name at least one rule.";
        }

        for (var index = 0; index < Rules.Count; index++)
        {
            var problem = Rules[index] is { } rule ? rule.Problem : "name is missing.";
            if (problem is not null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"rules[{index}].{problem}");
            }
        }

        var repeated = Rules.CountBy(static rule => rule.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(static name => name.Value > 1).Key;
        return repeated is null ? null : $"rules names {repeated} more than once.";
    }

    private string? CommandProblem() =>
        LocalAddressCommand.Count == 0
        || (DeclarationRules.IsAbsolutePath(LocalAddressCommand[0])
            && LocalAddressCommand.All(static argument => argument is not null && !argument.Any(char.IsControl)))
            ? null
            : "localAddressCommand must be the absolute path of a program and its arguments.";
}
