using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Workstation;

/// <summary>A ufw rule for incoming traffic.</summary>
/// <param name="port">The port or the range with its protocol, as <c>ufw status</c> prints it, such as <c>443/tcp</c> or <c>8000:8010/udp</c>.</param>
/// <param name="action">What ufw does with the traffic: <c>allow</c>, <c>limit</c>, <c>deny</c>, or <c>reject</c>.</param>
/// <param name="aliases">
/// Service names and ufw application profiles that mean the same port and protocol. An existing rule for one of them with the same action
/// counts as this rule, and one with another action conflicts with it.
/// </param>
/// <param name="from">
/// Optional. The IPv4 network that the traffic comes from, in CIDR notation, such as <c>192.0.2.0/24</c>. Without it the rule is for traffic from
/// anywhere, also over IPv6.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="port"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
public sealed class UfwRule(string port, string action, IReadOnlyList<string>? aliases = null, string? from = null)
{
    /// <summary>Gets the port or the range with its protocol.</summary>
    public string Port { get; } = port ?? throw new ArgumentNullException(nameof(port));

    /// <summary>Gets what ufw does with the traffic.</summary>
    public string Action { get; } = action ?? throw new ArgumentNullException(nameof(action));

    /// <summary>Gets the names that mean the same port and protocol.</summary>
    public IReadOnlyList<string> Aliases { get; } = aliases ?? [];

    /// <summary>Gets the IPv4 network that the traffic comes from, or <see langword="null"/> for anywhere.</summary>
    public string? From { get; } = from;

    /// <summary>Gets why the rule is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            var separator = Port.IndexOf('/', StringComparison.Ordinal);
            if (separator < 0 || Port[separator..] is not ("/tcp" or "/udp") || !DeclarationRules.IsPortRange(Port[..separator], ':'))
            {
                return "port must be a port or an ascending range with a protocol, such as 443/tcp or 8000:8010/udp.";
            }

            if (Action is not ("allow" or "limit" or "deny" or "reject"))
            {
                return "action must be allow, limit, deny, or reject.";
            }

            // WHY: ufw rewrites a network with host bits, and prints one address without its length, so the rule would never be found again.
            return From is not null && (Network(From) is not { PrefixLength: > 0 and < 32 } network || network.ToString() != From)
                ? "from must be an IPv4 network in CIDR notation without host bits, such as 192.0.2.0/24."
                : DeclarationRules.Entries(
                    Aliases, "aliases", "the name of a service or an application profile", static alias => DeclarationRules.IsName(alias, ".-_"));
        }
    }

    /// <summary>Gets the port or the range without its protocol, which ufw prints for a rule of every protocol.</summary>
    internal string PortWithoutProtocol => Port[..^"/tcp".Length];

    /// <summary>Gets the protocol.</summary>
    internal string Protocol => Port[^"tcp".Length..];

    /// <summary>Gets the rule as the arguments of <c>ufw</c>.</summary>
    internal string[] Command => From is null ? [Action, Port] : [Action, "from", From, "to", "any", "port", PortWithoutProtocol, "proto", Protocol];

    /// <summary>Gets the rule in words.</summary>
    internal string Description => From is null ? $"{Action} {Port}" : $"{Action} {Port} from {From}";

    /// <summary>Reports whether a network of ufw and the network of the rule have an address in common.</summary>
    internal bool Overlaps(string source) =>
        Network(source) is { } other && Network(From!) is { } own && (own.Contains(other.BaseAddress) || other.Contains(own.BaseAddress));

    /// <summary>Reads an IPv4 network, or one address, which ufw prints without its length.</summary>
    private static IPNetwork? Network(string text) =>
        IPNetwork.TryParse(text.Contains('/', StringComparison.Ordinal) ? text : text + "/32", out var network)
        && network.BaseAddress.AddressFamily == AddressFamily.InterNetwork ? network : null;
}
