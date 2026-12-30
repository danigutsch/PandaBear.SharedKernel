using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Numerics;

namespace SharedKernel.Workstation;

/// <summary>Compares the rules of the policy stores with the declared ones.</summary>
/// <param name="declaration">The declaration.</param>
internal sealed class HyperVRuleComparison(HyperVFirewallDeclaration declaration)
{
    /// <summary>The direction of every rule.</summary>
    public const string Direction = "Inbound";

    /// <summary>The action of every rule.</summary>
    public const string Action = "Allow";

    /// <summary>Whether every rule is enabled.</summary>
    public const string Enabled = "True";

    /// <summary>The profiles of every rule.</summary>
    public const string Profiles = "Any";

    /// <summary>The scope of a rule that holds for every address.</summary>
    public const string AnyAddress = "Any";

    /// <summary>The priority of an allow rule.</summary>
    public const int Priority = 2;

    /// <summary>Returns the declared rules that must be created or given other addresses, each with the stored rule, if there is one.</summary>
    /// <param name="persistent">The rules of the persistent store.</param>
    /// <param name="active">The rules of the active store.</param>
    /// <param name="addresses">The addresses of the host.</param>
    /// <exception cref="InvalidOperationException">An existing rule is not the declared one, so it is not changed.</exception>
    public List<(HyperVFirewallRule Rule, StoredHyperVRule? Current)> Pending(StoredHyperVRule[] persistent, StoredHyperVRule[] active, string[] addresses)
    {
        List<(HyperVFirewallRule, StoredHyperVRule?)> pending = [];
        foreach (var rule in declaration.Rules)
        {
            var saved = Find(persistent, rule.Name);
            var effective = Find(active, rule.Name);
            if (saved is null && effective is null)
            {
                pending.Add((rule, null));
                continue;
            }

            if (saved is null || effective is null || !IsConsistent(rule, saved, effective))
            {
                throw new InvalidOperationException(
                    $"The Hyper-V firewall rule {rule.Name} exists with other settings, in only one policy store, or from a group policy. Resolve it before an apply.");
            }

            if (NeedsScope(rule, saved, addresses))
            {
                pending.Add((rule, saved));
            }
        }

        return pending;
    }

    private bool IsConsistent(HyperVFirewallRule rule, StoredHyperVRule saved, StoredHyperVRule effective) =>
        Matches(rule, saved)
        && Matches(rule, effective)
        && saved.IsSavedLocally
        && effective is { IsLocal: true, IsEnforced: true }
        && saved.DisplayName == effective.DisplayName
        && IsSameScope(saved.LocalAddresses, effective.LocalAddresses)
        && IsSameScope(saved.RemoteAddresses, effective.RemoteAddresses);

    private bool Matches(HyperVFirewallRule rule, StoredHyperVRule stored) =>
        stored.Name == rule.Name
        && (stored.DisplayName == rule.DisplayName || rule.AcceptedDisplayNames.Contains(stored.DisplayName, StringComparer.Ordinal))
        && Guid.TryParse(stored.VmCreatorId, out var creator)
        && creator == declaration.VmCreatorId
        && (stored.Protocol == rule.Protocol || stored.Protocol == (rule.Protocol == "TCP" ? "6" : "17"))
        && stored.LocalPorts.SequenceEqual([rule.Port], StringComparer.Ordinal)
        && IsAny(stored.RemotePorts)
        && AllowsIncoming(stored);

    private static bool AllowsIncoming(StoredHyperVRule stored) =>
        stored.Direction is Direction or "1"
        && stored.Action is Action or "2"
        && stored.Enabled is Enabled or "1"
        && stored.Priority is 0 or Priority
        && stored.Profiles is Profiles or "0";

    private bool NeedsScope(HyperVFirewallRule rule, StoredHyperVRule stored, string[] addresses)
    {
        // WHY: The declared display name marks a rule of this step, whose scope can come from an earlier declaration.
        if (stored.DisplayName == rule.DisplayName)
        {
            return !IsSameScope(stored.LocalAddresses, addresses) || !IsSameScope(stored.RemoteAddresses, declaration.RemoteAddresses);
        }

        return IsAny(stored.LocalAddresses) && IsAny(stored.RemoteAddresses)
            ? true
            : throw new InvalidOperationException($"The Hyper-V firewall rule {rule.Name} has an address scope of its own. Resolve it before an apply.");
    }

    private static StoredHyperVRule? Find(StoredHyperVRule[] rules, string name)
    {
        var found = rules.Where(rule => rule.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        return found.Length <= 1
            ? found.FirstOrDefault()
            : throw new InvalidOperationException($"More than one Hyper-V firewall rule is named {name}.");
    }

    private static bool IsAny(string[] values) => values is [] or [AnyAddress or "*"];

    private static bool IsSameScope(string[] stored, IReadOnlyCollection<string> other) =>
        (IsAny(stored) && IsAny([.. other]))
        || stored.Select(Canonical).ToHashSet(StringComparer.Ordinal).SetEquals(other.Select(Canonical));

    /// <summary>Writes an address and the range that holds only it in the same way, and a range with a mask as one with a prefix.</summary>
    private static string Canonical(string value)
    {
        if (IPAddress.TryParse(value, out var address))
        {
            return address.ToString();
        }

        if (!IPNetwork.TryParse(WithPrefix(value), out var network))
        {
            return value;
        }

        return network.PrefixLength == network.BaseAddress.GetAddressBytes().Length * 8 ? network.BaseAddress.ToString() : network.ToString();
    }

    /// <summary>Replaces a contiguous IPv4 mask with its prefix length, because Windows returns the range 198.51.100.0/24 as 198.51.100.0/255.255.255.0.</summary>
    private static string WithPrefix(string value)
    {
        var separator = value.IndexOf('/', StringComparison.Ordinal);
        if (separator < 0
            || !IPAddress.TryParse(value[(separator + 1)..], out var mask)
            || mask.AddressFamily != AddressFamily.InterNetwork
            || mask.ToString() != value[(separator + 1)..])
        {
            return value;
        }

        var hostBits = ~BinaryPrimitives.ReadUInt32BigEndian(mask.GetAddressBytes());
        return (hostBits & (hostBits + 1)) == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{value[..separator]}/{BitOperations.LeadingZeroCount(hostBits)}")
            : value;
    }
}
